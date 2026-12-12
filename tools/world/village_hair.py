"""Combed hair for the village cast. Distances below are mm relative to the eye line.

The central part, swept sides and ponytail are separate surfaces on the same
head joint. Strand highlights use the length and cross-section of each lock,
so they travel with the scalp without alpha cards or transparent sorting.
"""
import numpy as np


def _unit(a):
    return a / np.maximum(1e-8, np.linalg.norm(a, axis=-1, keepdims=True))


def _smooth(x):
    x = np.clip(x, 0, 1)
    return x*x*(3-2*x)


def _path(row, t):
    """Catmull-Rom with non-looping endpoints."""
    row = np.asarray(row, dtype=float)
    u = np.clip(t, 0, 1)*(len(row)-1)
    i = np.minimum(len(row)-2, u.astype(int))
    a,b,c,d = [row[np.clip(i+k,0,len(row)-1)] for k in (-1,0,1,2)]
    f = (u-i)[(...,) + (None,)*(row.ndim-1)]
    return .5*(2*b+f*((c-a)+f*((2*a-5*b+4*c-d)+f*(3*(b-c)+d-a))))


def _col(name):
    return np.array(list(bytes.fromhex(name)), dtype=float)


class _Hair:
    def __init__(self, near):
        self.near = near
        self.sheets = []
        self.rng = np.random.default_rng(216)

    def panel(self, p, colors, outward=None):
        """One opaque sheet, with UV extending along (V) and across (U) the locks."""
        p = np.asarray(p)
        n,m,_ = p.shape
        u = np.cumsum(np.linalg.norm(np.diff(p,axis=1,prepend=p[:,:1]),axis=2),axis=1)
        v = np.cumsum(np.linalg.norm(np.diff(p,axis=0,prepend=p[:1]),axis=2),axis=0)
        uv = np.stack((u,v),axis=-1)*.001
        a = np.arange(n*m).reshape(n,m)[:-1,:-1].ravel()
        tri = np.vstack((np.stack((a,a+1,a+m),axis=1),np.stack((a+1,a+m+1,a+m),axis=1)))
        norm = _unit(np.cross(np.gradient(p,axis=1), np.gradient(p,axis=0)))
        if outward is None:
            outward = p-[0,26,0]
        if (norm*outward).sum() < 0:
            norm = -norm
            tri = tri[:,::-1]
        self.sheets.append((p.reshape(-1,3),norm.reshape(-1,3),
            np.broadcast_to(colors,p.shape).reshape(-1,3),uv.reshape(-1,2),tri))

    def lock(self, path, width, tint, guide=None, roundness=.25, dark=.36):
        """A convex tapered lock with one light-facing edge, not a tube."""
        p = np.asarray(path)
        light = np.array([-.96,.10,1.]) if self.near else np.array([-1.,1.])
        tangent = _unit(np.gradient(p,axis=0))
        up = p-[0,25,0] if guide is None else np.broadcast_to(guide,p.shape)
        cross = _unit(np.cross(tangent,up))
        normal = _unit(np.cross(cross,tangent))
        offset = cross[:,None,:]*light[None,:,None]+roundness*normal[:,None,:]*(1-light**2)[None,:,None]
        surface = p[:,None,:]+offset*np.asarray(width)[:,None,None]
        slope = (1-dark*np.abs(light))[None,:,None] if self.near else 1.
        strength = .72+.28*np.sin(np.linspace(.05,3,len(path)))
        self.panel(surface, tint*slope*strength[:,None,None],normal[:,None,:])

    def build(self, centre, material, put):
        p,n,c,uv,_ = [np.concatenate(a) for a in zip(*self.sheets)]
        indices,offset = [],0
        for positions,*_,tri in self.sheets:
            indices.append(tri+offset)
            offset += len(positions)
        if offset >= 65536:
            raise ValueError("Exceeded short hair index range")
        joints = np.zeros((offset,4),dtype=np.uint16)
        weights = np.zeros((offset,4),dtype=np.float32)
        joints[:,0] = 6
        weights[:,0] = 1
        linear = (np.clip(c,0,255)/255.)**2.2
        attrs = dict(POSITION=put((p*.001+centre).astype('f')),NORMAL=put(n.astype('f')),
                     COLOR_0=put(np.column_stack((linear,np.ones(offset))).astype('f')),
                     TEXCOORD_0=put(uv.astype('f')),JOINTS_0=put(joints),WEIGHTS_0=put(weights))
        return dict(material=material,attributes=attrs,
                    indices=put(np.concatenate(indices).astype(np.uint16).flatten()))


# Rows flow from the central part to the tie. The lowest row dips in
# front of the ear, sits above the helix and then hugs the mastoid.
_ALSU = [
    [(0,59,90),(21,56,86),(43,41,73),(57,24,55),(67,14,39),
     (70,-7,22),(73,11,2),(72,7,-24),(66,-16,-36),(55,-40,-49),(42,-65,-63),(16,-75,-86)],
    [(0,66,99),(24,67,93),(49,50,82),(65,31,64),(75,18,42),
     (76,11,20),(80,20,-3),(81,14,-32),(75,-9,-56),(63,-34,-70),(47,-56,-81),(21,-73,-96)],
    [(0,94,77),(28,93,76),(54,80,68),(70,64,55),(82,48,31),
     (87,37,6),(88,32,-17),(85,23,-42),(77,3,-65),(65,-24,-82),(49,-47,-94),(24,-66,-101)],
    [(0,114,49),(28,112,47),(54,102,40),(70,88,26),(81,73,9),
     (87,59,-11),(87,46,-34),(81,32,-55),(72,11,-77),(60,-15,-94),(44,-40,-106),(23,-59,-107)],
    [(0,121,15),(24,120,13),(47,112,6),(63,100,-8),(74,84,-24),
     (79,68,-42),(77,52,-59),(72,36,-76),(63,16,-92),(52,-8,-104),(38,-32,-112),(18,-52,-113)],
    [(0,116,-23),(20,114,-27),(37,108,-34),(49,99,-44),(58,86,-56),
     (61,71,-70),(60,55,-84),(56,39,-96),(50,19,-105),(41,-4,-112),(29,-26,-117),(14,-47,-117)],
    [(0,103,-54),(14,101,-57),(24,96,-64),(32,89,-72),(38,79,-82),
     (40,68,-91),(39,54,-101),(36,39,-109),(32,21,-114),(26,1,-118),(18,-22,-120),(9,-44,-120)],
    [(0,82,-80),(6,81,-82),(10,78,-86),(14,74,-91),(16,68,-96),
     (17,60,-103),(17,49,-109),(16,37,-115),(14,21,-119),(11,0,-122),(8,-21,-123),(4,-43,-122)],
    [(0,70,-94),(0,69,-95),(0,66,-98),(0,63,-101),(0,58,-105),
     (0,51,-110),(0,42,-114),(0,32,-118),(0,18,-122),(0,-1,-124),(0,-21,-124),(0,-42,-123)]
]


def _alsu(hair):
    near = hair.near
    for side in (-1,1):
        steps = np.linspace(0,1,26 if near else 13)
        def panel(params):
            p = _path(_path(np.transpose(_ALSU,(1,0,2)),steps).transpose(1,0,2),params).transpose(1,0,2)
            v = steps[:,None]
            u = params[None,:]
            p[:,:,0] *= side
            # A narrow, slightly wandering part, with lift either side.
            part = (8*np.sin(3*u+1.25)+.37*np.cos(31*u))*np.exp(-4*v)
            p[:,:,0] += part-side*.48*np.exp(-56*v)
            lift = np.exp(-((v-.12)/.12)**2)*_smooth((.54-u)/.36)
            p[:,:,1] += lift*(7.4-2.3*side*_smooth(v*14)) - 2.4*np.exp(-33*v)
            p[:,:,2] += lift*4.2
            p[:,:,1] -= 6*_smooth(v*3)*np.exp(-((u-.04)/.21)**2)
            p[:,:,2] -= 4*_smooth((v-.52)*4)
            # Pull the underside of the sweep against the nape.
            p[:,:,1] -= 7*_smooth((v-.5)*5)*(1-u)**3
            p[:,:,1] += (side*1.6+1.3*np.sin(16*u))*np.sin(np.pi*v)
            normal = _unit(p-[0,20,0])
            p += normal*(1.4*np.sin(u*31+v*3)*np.sin(np.pi*u)**.5)[:,:,None]
            return p,normal

        u = np.linspace(0,1,51 if near else 12)
        p,normal = panel(u)
        shade = 1+.13*np.cos(u*78)+.13*np.sin(u*55)
        crest = .80+.22*np.cos(steps*8-2.1)
        hair.panel(p,_col('302521')*shade[None,:,None]*crest[:,None,None])
        # A soft underlayer closes the space from the hairline behind
        # the ear to the gathered base. Fold its edge into the neck.
        edge = p[round(.54*(len(p)-1)): ,0]
        anchor = _path([(66,4,-21),(60,-18,-36),(46,-43,-52),
                        (30,-54,-64),(4,-56,-81)],np.linspace(0,1,len(edge)))
        anchor[:,0] *= side
        hair.panel(np.stack((edge,anchor,anchor*[.43,.95,.98]),axis=1),_col('251c19'))
        if near:
            # Broader locks alternate with broken highlights that follow the comb.
            for k,u in enumerate(np.linspace(.052,.95,23)):
                u += hair.rng.uniform(-.015,.015)
                t = steps
                bend = hair.rng.uniform(-.045,.045)*np.sin(t*7+k)*np.sin(np.pi*t)
                p,n = panel(u+bend)
                p,n = (q[np.arange(len(t)),np.arange(len(t))] for q in (p,n))
                root = p+n*hair.rng.uniform(.06,1.45)
                root[:,0] -= side*.9*np.exp(-31*t)
                root[:,1] -= 1.8*np.exp(-29*t)
                taper = .18+np.sin(np.pi*t)**.53
                tint = _col('40332b')*hair.rng.uniform(.64,1.24)
                hair.lock(root, (5.7 if k%2 else 4.3)*taper,tint,n,.27)
                if k%4!=3:
                    start = hair.rng.integers(1,5)
                    end = hair.rng.integers(13,25)
                    line = root+n*1.52
                    line[:,1] += np.sin(11*t+k)
                    hair.lock(line[start:end], .09+.43*np.sin(np.linspace(0,np.pi,end-start)),
                              _col('826448')*hair.rng.uniform(.73,1.15),n[start:end],.10,.19)

        # Tuck behind the ear, then release two thin locks at the temple.
        for k,points in enumerate([
            [(7,65,95),(29,59,95),(48,41,85),(60,19,71),(68,4,58),
             (76,-9,45),(81,-22,35),(77,-37,32),(70,-50,37),(74,-61,41)],
            [(23,64,92),(47,46,80),(63,18,65),(69,0,55),(70,-13,52),
             (73,-25,48),(70,-35,53),(66,-48,59)],
            [(64,37,65),(75,14,39),(79,-2,25),(79,-21,23),(82,-36,27),(78,-51,36),(79,-61,32)],
            [(77,10,-39),(73,-8,-45),(69,-28,-42),(67,-49,-39),(62,-61,-45),(63,-77,-48)],
            [(46,64,80),(64,44,74),(78,25,50),(88,17,16),(87,18,-19),(78,8,-40),(73,-8,-53)]
        ]):
            if k>0 and not near: continue
            t = np.linspace(0,1,22 if near else 10)
            p = _path(points,t)
            p[:,0] *= side
            p[:,1] += side*(1+2*k)*t
            p[:,2] += side*4*t**2
            if k == 0:
                p[:,0] += 6*(1-t)**3
                p[:,1] += side*11*t*t
                p[:,2] += 2*np.sin(7*t)-4*np.sin(np.pi*t)
            width = .12+[6.4,1.6,2.4,2.,1.1][k]*(1-t**1.6)
            hair.lock(p,width,_col('3b2b24'))
            if k == 0 and near:
                for j in range(4):
                    line = p.copy()
                    line[:,0] += side*width*(.32*j-.32)*np.sin(t*4)
                    line[:,2] += (width*.4+np.sin(t*8)+1)*np.sin(np.pi*t)
                    hair.lock(line,.14+width*[.23,.08,.28,.13][j],
                              _col(['211916','916b4a','50382d','2b211c'][j]))
        if near:
            # Fine wisps over the forehead, and a brighter curl turn at the ear.
            for k,points in enumerate([
                [(7,66,95),(20,59,95),(41,47,85),(52,33,76),(62,22,69),(68,11,62)],
                [(7,67,96),(23,60,93),(43,48,85),(59,24,76),(67,10,71),(69,-5,59)],
                [(8,66,93),(30,61,97),(48,42,87),(58,24,78),(68,9,63),(79,-14,46),(76,-25,43)],
                [(54,41,74),(66,19,63),(74,5,45),(77,-6,39),(75,-20,38),(72,-32,41)],
                [(70,3,36),(74,-5,30),(72,-22,27),(68,-30,29),(66,-44,34)],
                [(69,-15,-40),(73,-24,-36),(72,-40,-33),(66,-54,-35),(62,-61,-32)]
            ]):
                t = np.linspace(0,1,16)
                p = _path(points,t)
                p[:,0] *= side
                p[:,1] += (1.1+side*.9)*np.sin(t*5+k*.54)
                p[:,2] += side*5*t*t
                hair.lock(p,.13+(1-t**1.5)*[2.2,.72,1.34,.83,.76,1.15][k],
                          _col('47352b') if k!=3 else _col('845d3c'))
            # Small plain hoops pass through the lobes. Keep the light on the
            # forward edge and the underside in shadow, without an emissive pass.
            a,b = np.meshgrid(np.linspace(0,np.pi*2,8),np.linspace(0,np.pi*2,23))
            axis = np.stack((.54*side*np.sin(b),np.cos(b),.84*np.sin(b)),axis=-1)
            outward = axis*np.cos(a)[:,:,None]+np.sin(a)[:,:,None]*[.84*side,0,-.54]
            hoop = [75*side,-43,6]+axis*[7,8,7]+outward*1.35
            gold = .79+.14*np.sin(a+1.1)+.17*np.cos(3*b-.6)
            hair.panel(hoop,_col('f0b057')*gold[:,:,None],outward)
            a,b = np.meshgrid(np.linspace(0,np.pi*2,10),np.linspace(.05,np.pi-.05,7))
            ball = np.stack((np.sin(a)*np.sin(b),np.cos(b),np.cos(a)*np.sin(b)),axis=-1)
            stud = [78.4*side,-38.,11]+ball*2.15
            hair.panel(stud,_col('ffce73')*(.85+.22*np.cos(b))[:,:,None],ball)

    # Gathered hair bends clear of the winter scarf. A rust-coloured
    # cloth strip is wound around the base, with two free ends.
    t = np.linspace(0,1,14 if near else 9)
    a = np.linspace(0,2*np.pi,34 if near else 11)
    tail = _path([(0,-38,-91),(0,-30,-112),(3,-29,-125),(7,-35,-136),
                  (10,-49,-140),(8,-64,-140),(4,-84,-138),(-2,-100,-129)], t)
    width = _path([26,22,18,23,21,17,11,2],t)
    axis = _unit(np.gradient(tail,axis=0))
    left = _unit(np.cross(axis,[0,1,0]))
    up = np.cross(left,axis)
    outward = left[:,None,:]*np.cos(a)[None,:,None]+up[:,None,:]*np.sin(a)[None,:,None]
    hair.panel(tail[:,None,:]+outward*width[:,None,None],
               _col('332722')*(1+.19*np.sin(a*7))[None,:,None],outward)
    if near:
        for i in range(0,len(a)-1,2):
            line = tail+outward[:,i]*(width[:,None]+1)
            line[:,0] += 6*np.cos(7*t+i)*t
            line[:,1] += 10*np.sin(4*i)*t**3
            hair.lock(line,width*.18+.2,_col('564335'),outward[:,i])
    # Tie is behind the ear, clear of the collar even in a three-quarter view.
    strip = _path([(0,-32,-107),(1,-31,-110),(1,-30,-114),(1,-29,-117),(1,-29,-120),(1,-29,-123)],np.linspace(0,1,6))
    ring = np.array([22.,26.,26.,25.,23.,20.])
    hair.panel(strip[:,None,:]+outward[2]*ring[:,None,None],_col('984e32'),outward[2])
    for side in (-1,1):
        t = np.linspace(0,1,10 if near else 5)
        p = _path([(16,-29,-114),(30,-31,-120),(38,-43,-127),
                   (43,-61,-133),(39,-80,-135)],t)
        p[:,0] *= side
        p[:,1] -= (3+side*8)*t
        hair.lock(p,7.3-2*t,_col('ac5530'),[.5*side,.41,1],.2)


# Polar sections of Mansur's and Timur's crania. The narrower neck makes the
# tips tuck inward under the occiput. Ears are excluded from the sampling.
_SKULL = np.array([
    [99,89,80,74,63,59,50,53,56,60,62,69,71],
    [98,90,82,75,71,68,64,63,63,65,68,72,76],
    [98,90,86,82,77,73,71,70,72,73,75,79,83],
    [102,94,91,90,79,76,74,77,79,82,87,90,94],
    [101,103,100,89,76,75,76,79,84,87,94,98,103],
    [98,99,97,87,76,72,73,78,83,87,94,97,101],
    [88,88,85,78,70,66,67,72,78,80,85,89,90],
    [69,67,64,60,56,53,54,57,63,69,71,71,72],
    [43,42,42,39,37,37,39,42,47,52,53,53,55],
    [.15]*13
])


def _crop(hair, elder):
    def hairline(a):
        base = np.interp(np.abs(a),[0,23,37,44,52,58,66,73,80,88,100,109,117,123,136,155,180],
            [73,80,72,49,21,5,-11,-19,0,13,16,11,-7,-32,-47,-54,-56])
        if not elder:
            base -= 21*_smooth((75-np.abs(a))/25)
        return base+1.6*np.sin(np.radians(14*a))+.8*np.sin(np.radians(a*26))

    def scalp(a,y):
        age = 1 if elder else 1.05
        z = np.interp(y/age,[-55,-45,-35,-15,15,45,75,95,105,114],np.arange(len(_SKULL)))
        x = np.abs(a/15)
        i,j = np.minimum(z.astype(int),8),np.minimum(x.astype(int),11)
        s,t = z-i,x-j
        r = (1-s)*((1-t)*_SKULL[i,j]+t*_SKULL[i,j+1])+s*((1-t)*_SKULL[i+1,j]+t*_SKULL[i+1,j+1])
        if not elder:
            r += np.interp(x,[0,3,6,9,12],[4,0,-1,0,5])
        r += (3.3+1.65*np.cos(np.radians(a*3)))*_smooth((y-hairline(a))/13)-.75
        r += _smooth((y-81)/30)*3
        r += 2.8*_smooth((x-8)/3)*np.exp(-((y-6)/35)**2)
        rad = np.radians(a)
        return np.stack((r*np.sin(rad),y,r*np.cos(rad)),axis=-1)

    base = _col('88817a' if elder else '241e1b')
    a = np.linspace(-180.,180.,117 if hair.near else 43)
    t = np.linspace(0,1,16 if hair.near else 9)[:,None]
    y = (114 if elder else 119.7)*(1-t**1.5)+hairline(a)*t**1.5
    p = scalp(np.broadcast_to(a,y.shape),y)
    level = (.86+.14*np.sin(3*t))*(.96+.12*np.sin(np.radians(a*46)-t*9))
    hair.panel(p,base*level[:,:,None])
    if not hair.near:
        return
    for side in (-1,1):
        for i in range(120):
            a = 48+131.5*(i+hair.rng.random())/120
            v = np.linspace(0,1,8)
            # Locks sweep backwards above the ears, then downward at the nape.
            curve = np.interp(a,[48,75,101,130,180],[5,11,25,11,0])
            angle = side*(a-curve*(1-v)**1.5+1.4*np.sin(np.pi*v))
            end = hairline(a*side)+hair.rng.uniform(-2.8,5.4)
            y = end+(hair.rng.uniform(27,53)-end)*(1-v)
            y = np.maximum(y,hairline(angle)+3*(1-v)-.5)
            p = scalp(angle,y)
            guide = _unit(p-[0,19,0])
            p += guide*(.12+hair.rng.random()*1.25)*np.sin(np.pi*v[:,None])**.7
            width = (.11+np.sin(np.pi*v)**.62)*hair.rng.uniform(.68,2.52)
            tint = base*hair.rng.uniform(.98,1.68 if elder else 1.9)
            hair.lock(p,width,tint,guide,.38,.43)


def refine_hair(d,arr,put):
    """Replace only the hair mesh surfaces on the existing skeletons."""
    meshes = {n['name']:d['meshes'][n['mesh']] for n in d['nodes'] if 'mesh' in n}
    mat = next((i for i,m in enumerate(d['materials']) if m.get('name')=='PortraitHair'),None)
    if mat is None:
        mat = len(d['materials'])
        d['materials'].append(dict(name='PortraitHair',doubleSided=True,
            pbrMetallicRoughness=dict(metallicFactor=0,roughnessFactor=.76)))
    for hero in ('Alsu','Mansur','TimurHazrat'):
        eyes = arr(meshes[hero+'_FaceEyes_LOD0']['primitives'][0]['attributes']['POSITION'])
        centre = np.r_[eyes[[0,len(eyes)//2],:2].mean(0),0.]
        for lod in (0,1):
            hair = _Hair(lod==0)
            if hero=='Alsu':
                _alsu(hair)
            else:
                _crop(hair,hero=='Mansur')
            part = 'LeadHair' if hero=='Alsu' else 'Hair'
            meshes[f'{hero}_{part}_LOD{lod}']['primitives'] = [hair.build(centre,mat,put)]
