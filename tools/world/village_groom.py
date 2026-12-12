"""High swept silver hair, a dark chignon and a short side crop.

Guide rows run from the hairline, over the ear, up to the knot. Coordinates
are millimetres around the eye midpoint. The geometry is baked once per LOD.
"""
import numpy as np

from village_hair import _Hair, _col, _crop, _path, _smooth, _unit


# Half of a hair cap. The lower edge follows the temples, dips to a point
# ahead of the ear, arches above it and then turns in at the nape.
_SWEEP = np.array([
    [(0,54,76),(22,55,72),(40,47,63),(53,30,50),(62,14,33),(64,-11,25),
     (65,2,16),(66,12,4),(65,8,-14),(62,-12,-23),(54,-39,-32),(35,-56,-43),(0,-61,-50)],
    [(0,60,88),(23,60,85),(43,53,76),(57,37,62),(68,19,43),(70,-1,30),
     (71,10,19),(73,16,3),(72,13,-16),(70,-7,-31),(61,-35,-42),(41,-54,-55),(0,-59,-65)],
    [(0,79,87),(26,78,83),(49,68,73),(65,51,59),(74,34,41),(76,20,23),
     (77,23,11),(79,26,-2),(78,22,-24),(75,6,-40),(66,-24,-55),(46,-43,-69),(0,-49,-81)],
    [(0,104,61),(27,101,58),(51,89,51),(67,75,35),(77,60,18),(81,49,1),
     (81,45,-10),(80,40,-23),(79,31,-38),(75,16,-56),(64,-6,-70),(43,-24,-85),(0,-34,-96)],
    [(0,116,22),(25,114,19),(45,107,13),(61,95,0),(72,82,-16),(76,68,-31),
     (76,60,-40),(74,52,-51),(70,42,-61),(64,30,-74),(54,14,-85),(34,0,-94),(0,-6,-101)],
    [(0,115,-26),(20,113,-28),(38,106,-32),(51,97,-40),(60,86,-49),(64,76,-57),
     (63,69,-65),(60,63,-72),(56,55,-79),(50,47,-86),(41,38,-93),(26,31,-99),(0,28,-103)],
    [(0,96,-68),(13,95,-68),(21,92,-71),(30,88,-73),(37,83,-76),(42,76,-80),
     (43,73,-83),(41,70,-85),(38,66,-89),(34,61,-93),(26,56,-97),(15,52,-100),(0,50,-101)],
    [(0,79,-82),(6,78,-82),(11,77,-83),(15,76,-84),(17,75,-86),(18,73,-88),
     (19,72,-89),(18,71,-90),(17,70,-92),(13,69,-94),(10,67,-95),(5,66,-96),(0,65,-96)]
], dtype=float)


def _bun(hair, silver, tint):
    # A spiral through the knot, with the loose tip tucked in the centre.
    centre = [2,67,-96] if silver else [-3,57,-100]
    size = [45,36,32] if silver else [48,43,38]

    def wind(u, v):
        a = u + 2.45*v + .25*np.sin(3*u+v)
        b = np.pi*v
        normal = np.stack((np.sin(a)*np.sin(b), np.cos(a)*np.sin(b), np.cos(b)), axis=-1)
        radius = 1+.067*np.sin(8*u+v*5)+.043*np.sin(5*u+v*3)
        p = centre + normal*size*radius[..., None]
        p[...,2] += 12*_smooth((v-.81)/.18)
        p[...,1] += 3*np.sin(a*2)*np.sin(b)
        return p, normal

    u,v = np.meshgrid(np.linspace(0,2*np.pi,56 if hair.near else 19),
                      np.linspace(.035,.998,18 if hair.near else 9))
    p,n = wind(u,v)
    hair.panel(p,tint*(.86+.13*np.cos(8*u+v*5)+.09*np.sin(17*u))[...,None],n)
    if hair.near:
        v = np.linspace(.21,.992,17)
        for k in range(28):
            u = k*np.pi/14+.10*np.sin(v*6+k)
            p,n = wind(u,v)
            w = .08+(4.4 if k%3 else .85)*np.sin(v*np.pi)
            hair.lock(p+n*.66,w,tint*hair.rng.uniform(.88,1.4),n,.36,.25)


def _upsweep(hair, silver):
    tint = _col('988f84' if silver else '2b201e')
    shine = _col('e0ddd7' if silver else '694d41')
    t = np.linspace(0,1,22 if hair.near else 14)
    grid = _path(_SWEEP,t).transpose(1,0,2)
    for side in (-1,1):
        def comb(u):
            # Drifting part to one side and a low wave above the temple.
            p = _path(grid,u).transpose(1,0,2)
            p[...,0] *= side
            a,b = np.meshgrid(u,t)
            wave = np.sin(np.pi*a)*np.sin(np.pi*b)
            gather = _smooth((b-.50)*2)
            p[...,1] -= (0 if silver else 13)*gather
            p[...,1] += (4 if silver else -3)*wave
            if silver:
                p[...,0] *= 1.091
                p[...,1] *= 1.056
                p[...,2] *= 1.055
            lift = np.exp(-((b-.32)/.21)**2-((a-.16)/.18)**2)
            p[...,1] += (6+side*5 if silver else -4-side*2)*lift
            if silver:
                p[...,0] += 13*np.sin(6*b)*np.exp(-9*a*a-3*b*b)
            p[...,2] += (2 if silver else 1)*lift
            p[...,0] += (-20 if silver else 18)*np.exp(-10*a*a-3*b*b)
            # Fine undulations at the roots break up an otherwise cut edge.
            p[...,1] += (1.3*np.sin(42*a)+.63*np.sin(122*a+side*1.6))*np.exp(-13*b)
            if not silver:
                # Shallow, off-centre part and a tighter fit along the nape.
                p[...,1] -= 5*np.exp(-((b-.24)/.28)**2-66*a*a)
                p[...,1] -= 5*_smooth((.39-b)*5)*np.exp(-((a-.16)/.125)**2)
                p[...,2] += 7*_smooth((a-.68)*5)*(1-gather)
            p[...,0] -= side*.42*np.exp(-95*a)
            p[...,1] += wave*(side*2.7 + 1.4*np.sin(a*31+5*b))
            p[...,2] += wave*2.1*np.cos(11*b+side*5*a)
            n = _unit(p-[0,19,1])
            p += n*(wave*(1.9*np.cos(45*a+7*b)+.61*np.cos(90*a-4*b)))[...,None]
            return p,n

        u = np.linspace(0,1,52 if hair.near else 24)
        p,n = comb(u)
        shade = 1+.077*np.cos(69*u)+.07*np.sin(143*u+side)
        level = .79+.22*np.sin(4*t+.37)
        hair.panel(p,tint*level[:,None,None]*shade[None,:,None],n)
        # Turn the edge into the scalp, including at the nape.
        edge = p[0]
        hair.panel(np.stack((edge,edge*[.85,.88,.79])),tint*.73,n[:1])
        if hair.near:
            for k in range(34):
                a = (k+.2+hair.rng.random()*.5)/34
                uv = a+.013*np.sin(9*t+2*k)*np.sin(np.pi*t)
                p,n = comb(uv)
                ix = np.arange(len(t))
                p,n = p[ix,ix],n[ix,ix]
                bend = np.sin(np.pi*t)**.54
                p += n*(hair.rng.uniform(.36,1.4)*bend)[:,None]
                w = (.09+bend)*hair.rng.uniform(2.5,5.6)
                hair.lock(p,w,tint*hair.rng.uniform(.90,1.31),n,.32,.26)
                # Interrupted specular ribbons vary in width and length.
                start = hair.rng.integers(1,7)
                end = hair.rng.integers(12,len(t)+1)
                j = slice(start,end)
                strand = p+n*(.86+w*.31)[:,None]
                strand[:,1] += .76*np.sin(9*t+k)
                hair.lock(strand[j],.08+hair.rng.uniform(.23,.75)*np.sin(np.linspace(0,np.pi,end-start)),
                          shine*hair.rng.uniform(.78,1.07),n[j],.12,.21)
        # Short fine grey strands tuck behind the ears. Two face-framing
        # locks on the dark hairstyle taper separately at cheek level.
        for k,row in enumerate([
            [(22,59,84),(40,52,80),(54,39,71),(65,22,55),(69,6,42),
             (72,-12,39),(75,-27,44),(72,-40,48),(70,-56,46),(73,-66,40)],
            [(49,52,70),(60,34,62),(66,15,51),(68,-3,42),(72,-18,36),
             (73,-30,39),(71,-41,42)],
            [(60,39,56),(70,22,42),(75,14,23),(77,16,2),(77,12,-16),
             (75,4,-32),(69,-9,-41),(63,-25,-42)],
            [(66,18,-41),(68,-2,-44),(63,-22,-48),(54,-37,-43),(53,-51,-39)]
        ]):
            if silver and k!=3:
                continue
            if not hair.near and k not in (0,2):
                continue
            v = np.linspace(0,1,18 if hair.near else 10)
            p = _path(row,v)
            p[:,0] *= side
            p[:,1] += (7*side-2*k)*v**2
            p[:,2] += side*4*np.sin(6*v+1)
            if silver:
                p *= [1.071,1.08,1.03]
            w = .12+[4.5,1.65,2.4,1.6][k]*(1-v**1.5)
            hair.lock(p,w,tint*1.05)
            if hair.near:
                for j in range(3):
                    line = p+_unit(p-[0,24,0])*w[:,None]*.32
                    line[:,2] += (1.55*j-.84)*np.sin(v*7+k)
                    line[:,0] += side*1.2*np.sin(v*5+j)
                    hair.lock(line,.11+[.32,1.72,.56][j]*(1-v**1.4),
                              shine*.88 if not j else tint*(1.34-j*.21))
        # A few broken curls connect the hairline to the temple.
        if hair.near:
            for k in range(7):
                j = np.linspace(0,1,13)
                p = _path([(29,62,75),(46,53,71),(59,36,55),(67,18,37),
                           (69,4,30),(67,-14,29)],j)
                p[:,0] *= side
                p[:,1] += (2.1*k-9)*j+2*np.sin(6*j+k)
                p[:,2] += 4*np.sin(j*5+.82*k)
                if silver:
                    p *= [1.056,1.074,1.02]
                    p[:,0] += side*2.7*np.sin(j*8+k)
                    p[:,1] += 1.9*np.cos(j*11+k)
                else:
                    p[:,1] -= 4*(1-j)
                hair.lock(p,.095+hair.rng.uniform(.31,1.28)*(1-j**1.6),
                          tint*hair.rng.uniform(.87,1.49))
    if not silver:
        _sweep_fringe(hair,tint,shine)
    _bun(hair,silver,tint)


def _sweep_fringe(hair, tint, shine):
    # A long side sweep carried back into the knot above the left ear.
    outline = [
        [(19,65,85),(2,57,91),(-22,47,91),(-42,37,82),(-57,27,64),
         (-67,15,47),(-73,10,26),(-76,14,3),(-74,15,-26),(-67,15,-47)],
        [(20,74,85),(2,68,95),(-24,58,95),(-48,47,83),(-64,37,67),
         (-73,26,47),(-79,20,25),(-80,21,0),(-77,22,-29),(-69,23,-53)],
        [(17,81,78),(0,84,86),(-27,77,87),(-48,65,77),(-64,51,60),
         (-75,40,39),(-80,33,16),(-81,29,-5),(-78,28,-27),(-69,28,-51)],
        [(9,94,67),(-5,94,71),(-28,87,74),(-46,74,66),(-63,63,51),
         (-73,53,33),(-78,45,11),(-78,40,-8),(-76,34,-26),(-66,35,-48)]
    ]
    t = np.linspace(0,1,22 if hair.near else 11)
    layer = _path(np.transpose(outline,(1,0,2)),t).transpose(1,0,2)
    layer[...,2] -= 19*(1-t)**6
    layer[...,1] += 4*(1-t)**2
    layer[...,0] += 8*t**5
    layer[...,1] += np.linspace(-2,4,4)[:,None]*np.sin(5*t)
    layer[2:,:,0] -= np.linspace(2,12,2)[:,None]*(1-t)**2
    layer[2:,:,2] -= np.linspace(3,14,2)[:,None]*(1-t)**2
    u = np.linspace(0,1,14 if hair.near else 7)
    panel = _path(layer,u).transpose(1,0,2)
    hair.panel(panel,tint*.94)
    if hair.near:
        for i in range(12):
            p = _path(layer,np.array([i/12]))[0]
            n = _unit(p-[0,20,0])
            p[:,1] += 1.2*np.sin(i*3+t*11)
            w = .14+hair.rng.uniform(2.4,4.2)*np.sin(np.pi*t)**.66
            hair.lock(p+n*.87,w,tint*hair.rng.uniform(1,1.5),n,.51)
            hair.lock((p+n*(w*.51+1)[:,None])[2:-2],.14+w[2:-2]*.115,
                      shine*hair.rng.uniform(.65,1.05),n[2:-2])
        for k in range(4):
            p = layer[0].copy()
            p[:,1] -= (6+k)*np.sin(t*6+.80*k)
            p[:,2] += 2*np.sin(8*t+k)
            hair.lock(p,.14+(.47+.1*k)*np.sin(np.pi*t),tint*1.2)


def _short(hair):
    _crop(hair,False)
    for p,n,*_ in hair.sheets:
        p *= [1.06,.955,.987]
        n[:] = _unit(n/[1.06,.955,.987])
    # Cropped sides and a soft, oblique ridge combed across the forehead.
    guides = [
        [(-64,49,20),(-48,65,57),(-28,66,79),(-12,62,88),
         (6,59,92),(23,55,87),(39,50,78),(49,41,66),(55,34,53)],
        [(-71,60,5),(-57,79,43),(-38,84,66),(-13,82,82),
         (12,78,86),(33,75,79),(49,66,68),(59,54,54),(63,38,38)],
        [(-69,68,-17),(-53,92,18),(-32,104,42),(-5,104,55),
         (23,103,54),(41,94,46),(54,78,35),(63,63,26),(70,48,13)],
        [(-63,67,-40),(-47,97,-16),(-23,114,-7),(3,117,-1),
         (28,114,-2),(46,102,-7),(61,86,-9),(69,64,-12),(74,42,-17)],
        [(-56,59,-54),(-44,89,-49),(-17,101,-48),(9,101,-44),
         (31,103,-42),(45,89,-45),(54,73,-47),(60,58,-48),(65,42,-47)]
    ]
    t = np.linspace(0,1,15 if hair.near else 8)
    base = _path(np.transpose(guides,(1,0,2)),t).transpose(1,0,2)
    # Drape the guides on the actual crop. The crown and fringe span
    # several steep gradients, so interpolate distances along radial rays.
    eye = np.array([0,18,0])
    scalp = hair.sheets[0][0]-eye
    dirs = _unit(scalp)
    rad = np.linalg.norm(scalp,axis=-1)

    def fitted(u):
        guide = _path(base,u).transpose(1,0,2)
        n = _unit(guide-eye)
        cosine = np.einsum('ijk,nk->ijn',n,dirs)
        near = np.argpartition(-cosine,5,axis=-1)[...,:5]
        inverse = 1/(.0002+1-np.take_along_axis(cosine,near,axis=-1))
        r = (inverse*rad[near]).sum(-1)/inverse.sum(-1)
        lift = 4.3*np.sin(np.pi*t[:,None])*np.sin(np.pi*u[None,:])**.54
        return eye+n*(r+lift-.84)[...,None],n

    # Shade the root layer beneath the lifted crown.
    u = np.linspace(0,1,18 if hair.near else 8)
    panel,_ = fitted(u)
    hair.panel(panel,_col('251c19'))
    if not hair.near:
        return
    u = (np.arange(30)+hair.rng.uniform(.09,.95,30))/30
    lines, guide = fitted(u)
    rise = np.sin(np.pi*t)**.68
    for k in range(len(u)):
        p,n = lines[:,k],guide[:,k]
        p += n*(hair.rng.uniform(.17,1.12)*rise)[:,None]
        p[:,1] += .72*np.sin(k*2+t*9)
        p[:,2] += 1.3*np.sin(11*t+k)*rise
        w = .21+rise**1.3*hair.rng.uniform(3.1,6.6)
        hair.lock(p,w,_col('302521')*hair.rng.uniform(.76,1.25),n,.43)
        if k%4 != 3:
            j = slice(hair.rng.integers(1,5),hair.rng.integers(10,15))
            hair.lock((p+n*(w*.43+.16)[:,None])[j],.14+rise[j]*.55,
                      _col('725746')*hair.rng.uniform(.58,.93),n[j])


def groom(d,arr,put):
    """Reuse the existing hair material and the original head joints."""
    meshes = {n['name']:d['meshes'][n['mesh']] for n in d['nodes'] if 'mesh' in n}
    mat = next(i for i,m in enumerate(d['materials']) if m.get('name')=='PortraitHair')
    for who in ('Tamara','Naila','Rinat'):
        eyes = arr(meshes[who+'_FaceEyes_LOD0']['primitives'][0]['attributes']['POSITION'])
        centre = np.r_[eyes[[0,len(eyes)//2],:2].mean(0),-.043 if who=='Tamara' else 0.]
        for lod in (0,1):
            hair = _Hair(lod==0)
            if who == 'Rinat':
                _short(hair)
            else:
                _upsweep(hair,who=='Tamara')
            meshes[f'{who}_Hair_LOD{lod}']['primitives'] = [hair.build(centre,mat,put)]
