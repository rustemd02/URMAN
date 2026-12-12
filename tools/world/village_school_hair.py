"""Three school haircuts in millimetres around each child's eye line."""
import numpy as np

from village_hair import _Hair, _col, _path, _smooth, _unit


# Radial sections measured at 20 degree intervals from the forehead.
# The younger boy wears a cap. His brother has a full, side-swept crown.
_SHORT = np.array([
    [104,101,93,76,71,70,69,67,65,66],
    [104,103,96,81,75,79,77,77,79,80],
    [105,103,97,84,82,86,92,96,97,99],
    [106,104,96,83,81,86,93,99,102,104],
    [104,102,95,82,80,85,91,97,100,103],
])
_CROP = np.vstack((_SHORT, [
    [107,104,97,88,84,86,93,99,103,105],
    [101,99,93,81,79,80,87,91,94,97],
    [90,88,80,70,68,68,75,79,83,86],
    [73,71,63,56,52,52,56,60,61,62],
    [49,46,43,38,34,32,31,34,35,35],
    [28,27,24,21,19,18,17,17,18,19],
    [.1]*10
]))
_BOB = np.array([
    [101,99,90,81,79,80,74,68,67,66],
    [101,99,92,85,92,96,93,89,87,86],
    [101,99,92,86,89,92,95,98,99,100],
    [101,98,93,86,86,87,91,95,97,99],
    [99,97,91,85,84,84,88,92,95,95],
    [88,87,83,77,71,71,75,79,81,82],
    [66,65,61,55,51,48,50,53,55,55],
    [39,37,35,32,29,27,28,30,31,31],
    [21,20,19,17,16,15,16,17,18,18],
    [.15]*10
])


def _crown(hair,girl,younger,base):
    def hairline(a):
        if girl:
            bottom = np.interp(np.abs(a),[0,21,35,47,58,66,73,81,92,108,124,145,180],
                             [48,47,44,32,10,-32,-53,-64,-71,-66,-63,-62,-58])
        else:
            bottom = np.interp(np.abs(a),[0,20,37,46,57,65,75,81,91,103,114,124,140,165,180],
                             [42,39,32,23,9,-7,-15,-4,9,10,5,-20,-34,-38,-41])
            if not younger:
                bottom += 6*_smooth((np.abs(a)-115)/22)
        return bottom+np.sin(np.radians(9*a))*2.5+np.sin(np.radians(23*a))*1.34

    def point(a,y):
        table = _BOB if girl else _SHORT if younger else _CROP
        levels = [-78,-50,-15,17,50,78,98,109,114,115] if girl else [-45,-28,-5,19,43]
        if not (girl or younger):
            levels += [54,68,84,98,107,112,114]
        z = np.interp(y,levels,np.arange(len(levels)))
        k = np.abs(a/20)
        i,j = np.minimum(z.astype(int),len(levels)-2),np.minimum(k.astype(int),8)
        f,t = z-i,k-j
        r = (1-f)*((1-t)*table[i,j]+t*table[i,j+1])+f*((1-t)*table[i+1,j]+t*table[i+1,j+1])
        if girl:
            r += (3.4+2.6*np.sin(np.radians(a*8)+y*.038))*_smooth((112-y)/15)
            r -= (5.9+np.sin(a*.09)*2.3)*_smooth((-y-49)/22)
            r += 2.7*np.exp(-((y+32)/20)**2)*_smooth((np.abs(a)-66)/24)
        else:
            cap = 1 if younger else 1-_smooth((y-10)/29)
            r += (3.8+1.25*np.sin(np.radians(a*15)+y*.102))*_smooth((np.abs(a)-29)/24)*cap
            r -= 3.8*_smooth((y-14)/27)*cap
            if not younger:
                r -= np.interp(k,[0,3,5,8,9],[2,5,5,3,1])*cap
                r += (2.9+1.25*np.sin(np.radians(a*12)+y*.086))*(1-cap)*_smooth((114-y)/18)
        rad = np.radians(a)
        return np.stack((r*np.sin(rad),y,r*np.cos(rad)),axis=-1)

    n = 85 if hair.near else 37
    m = (10 if younger and not girl else 22) if hair.near else (6 if younger and not girl else 13)
    a = np.linspace(-180.,180.,n)
    v = np.linspace(0,1,m)[:,None]
    top = 115 if girl else 48 if younger else 114
    y = top + (hairline(a)-top)*v**(1 if top==48 else 1.54)
    p = point(np.broadcast_to(a,y.shape),y)
    level = (.93+.17*np.sin(v*4))*(.96+.12*np.sin(np.radians(a*31)-v*8))
    # Turn the exposed hem back under the hair to meet the neck.
    hem = p[-1]*[.74 if girl else .91,1,.74 if girl else .91]+[0,3,0]
    hair.panel(np.concatenate((p,hem[None])),base*np.vstack((level,level[-1]*.54))[:,:,None])
    if not hair.near:
        return

    rng = hair.rng
    for side in (-1,1):
        count = 68 if girl else 60
        for i in range(count):
            a = (i+rng.random())*180/count
            if not girl and younger and a<39:
                continue
            t = np.linspace(0,1,15 if girl else 10)
            bottom = hairline(a*side)+rng.uniform(-5,5)
            root = rng.uniform(27,39) if top==48 else rng.uniform(108,top-.5)
            y = root+(bottom-root)*t
            amplitude = 2.8 if girl else 3 if younger else 1.18
            curve = np.sin(np.pi*t)*np.sin(t*6+a*.17)*amplitude
            sweep = (13 if girl else 12)*np.sin(np.radians(a))*(1-t)
            ang = side*(a+curve-sweep)
            if not girl and not younger:
                ang += 26*np.sin(np.pi*t)*np.exp(-(a/64)**2)
            p = point(ang,y)
            if girl:
                p[:,1] += rng.uniform(-3.2,3.8)*t**3
                p[:,0] += 1.82*np.sin(t*6+a*.4)*np.sin(t*np.pi)
                p[:,[0,2]] *= 1-.022*t[:,None]**5
            guide = _unit(p-[0,19,0])
            p += guide*(.45+rng.uniform(.25,1.52)*np.sin(np.pi*t))[:,None]
            width = (.08+np.sin(t*np.pi)**.49)*rng.uniform(2.5,5.6 if girl else 4.8)
            hair.lock(p,width,base*rng.uniform(.93,1.61 if girl else 1.48),guide,.35,.33)
            if i%4==0:
                start = 1+i%3
                hair.lock(p[start:-1]+guide[start:-1]*1.6,width[start:-1]*.14,
                          base*1.68,guide[start:-1],.22,.25)


def _forelock(hair,points,base,width,thickness=.32):
    t = np.linspace(0,1,14 if hair.near else 6)
    p = _path(points,t)
    w = width*(.016+np.sin((.12+.88*t)*np.pi)**.86)*(1-.18*t**3)
    hair.lock(p,w,base,roundness=thickness)
    if hair.near:
        normal = _unit(p-[0,16,0])
        across = _unit(np.cross(np.gradient(p,axis=0),normal))
        for shift,bright in [(-.36,1.48),(.26,1.25)]:
            line = p+normal*w[:,None]*thickness+across*w[:,None]*shift
            hair.lock(line,.11+w*.085,base*bright,normal,.15,.25)


def _girl(hair,base,slides=True):
    # A short bob with a side part, a light fringe and two enamel slides.
    # Keep the outline of each bang consistent through LOD switches.
    rng = np.random.default_rng(214)
    for i in range(15):
        t = i/14
        x = -55+110*t+rng.uniform(-2,2)
        edge = 28.7+4.1*np.sin(t*6+.08)+1.8*np.sin(i*3.1)+rng.uniform(-2,2)
        bend = ((4 if x>21 else -6)+1.4*np.sin(i*2))*np.sin(t*np.pi)
        points = [(x*.27+15,96,56),(x*.59+9,77,85-10*(x/52)**2),
                  (x*.82+7,53,102-15*(x/52)**2),
                  (x,edge+8,108-20*(x/52)**2),
                  (x+bend,edge,105-19*((x+bend)/52)**2)]
        width = rng.uniform(6.2,9.7)
        _forelock(hair,points,base*(.99+.22*np.sin(i*1.9)),width,.26)
        if hair.near and i%2:
            line = np.array(points,float)
            line[-1,1] -= 4.1
            line[:,2] += [0,1.2,2.1,2.8,1.9]
            line[-1,0] += hair.rng.uniform(-5,5)
            hair.lock(_path(line,np.linspace(0,1,16)),np.linspace(1.5,.14,16),base*1.56)
    for side in (-1,1):
        for k,points in enumerate([
            [(29,83,78),(50,61,82),(65,36,68),(75,6,56),(76,-21,48),(70,-40,53)],
            [(52,65,74),(69,49,60),(79,20,47),(86,-12,37),(84,-38,37),(74,-53,47)],
            [(70,46,55),(85,23,36),(92,-8,26),(94,-36,25),(90,-57,37),(81,-64,43)],
            [(74,25,48),(78,-6,51),(73,-27,52),(74,-44,58)],
            [(75,21,41),(80,-7,43),(83,-31,39),(79,-53,49)],
            [(75,24,57),(78,5,55),(79,-17,50),(77,-29,54),(74,-43,59)],
            [(86,3,41),(89,-18,42),(89,-38,42),(84,-52,42),(80,-62,41)],
            [(82,21,51),(84,4,50),(85,-21,48),(81,-35,53),(79,-48,55)]
        ]):
            if k>2 and not hair.near:
                continue
            p = np.array(points,float)
            p[:,0] *= side
            p[:,1] += side*(4.2 if k>2 else 1.7)
            _forelock(hair,p,base*(1.17+.11*(k%4)),[9,11,8,1.3,1.6,1.6,1.1,.91][k])
    if not slides:
        return
    for i in range(2):
        t = np.linspace(0,1,11 if hair.near else 5)
        p = _path([(68,26,72),(77,23,62),(83,22,53),(86,22,42)],t)
        p[:,1] -= 6*i
        w = .38+2*np.sin(t*np.pi)**.38
        hair.lock(p,w,_col('e8ae60' if i else '9ec9be'),roundness=.61,dark=.26)


def _boy(hair,base,younger):
    for side in (-1,1):
        for k,points in enumerate([
            [(56,34,71),(61,25,68),(67,18,65),(70,10,59),(68,6,57)],
            [(63,29,57),(71,19,50),(77,9,39),(76,-5,35),(72,-13,36)],
            [(74,28,42),(79,18,30),(85,8,18),(85,-7,22),(82,-17,24)],
            [(76,16,-27),(81,5,-39),(81,-8,-49),(74,-16,-55),(72,-24,-53)],
            [(52,33,86),(56,28,85),(58,19,82),(60,14,78)],
            [(62,18,70),(68,9,60),(71,1,54),(68,-8,51)],
            [(81,13,20),(85,6,12),(86,-5,17),(84,-11,15)],
            [(58,30,78),(62,23,74),(66,12,69),(68,6,63),(68,1,58)],
            [(54,28,84),(60,19,80),(63,12,74),(65,8,67)]
        ]):
            if (not hair.near and k>3) or (not younger and k in (3,4,6,7,8)):
                continue
            p = np.array(points,float)
            p[:,0] *= side
            p[:,1] += side*1.5
            if not younger:
                p[:,0] *= .936
                p[:,1] += 4
                p[:,2] -= 5
            _forelock(hair,p,base*(1.12+.16*np.cos(k*3)),[6,7,5,6,3,1,1.6,2.3,1.4][k])
    if younger:
        for i in range(4):
            offset = np.array([i*3,2*np.cos(i*3),-i*1.3])
            p = np.array([(42,37,93),(43,31,96),(41,26,99),
                          (36,22,102),(32,19,103)])+offset
            _forelock(hair,p,base*(1.12+.05*i),4.6-.41*i)
    else:
        # A part above the right brow with irregular short ends.
        for i,x in enumerate(np.linspace(-57,50,16)):
            edge = 37+4*np.sin(i*1.4)-9*np.sin(i*.32)
            p = [(-24+.32*x,102,57),(-6+.63*x,86,89-.004*x*x),
                 (9+.83*x,64,108-.006*x*x),(x+6,47,109-.007*x*x),
                 (x,edge,105-.006*x*x)]
            _forelock(hair,p,base*(1.25+.27*np.cos(i*3)),6.1+1.8*np.sin(i))


def school_hair(d,arr,put):
    """Keep the bob with slides separate from the grown residents' hair."""
    nodes = {n['name']:n for n in d['nodes']}
    material = next(i for i,m in enumerate(d['materials']) if m.get('name')=='PortraitHair')
    for who,variant in [('Alsu','Kid'),('PhoneGuy','Kid'),('PhoneGuy','Older')]:
        donor = nodes[f'{who}_{variant}FaceEyes_LOD0']
        # During generation only the first vertex of each eye is centred
        # on its iris. Final GLBs have brows and lashes on separate surfaces.
        primitives = d['meshes'][donor['mesh']]['primitives']
        eyes = arr(primitives[0]['attributes']['POSITION'])
        if len(primitives)==1:
            origin = eyes[[0,len(eyes)//2]].mean(0)
        else:
            origin = .5*(eyes.max(0)+eyes.min(0))
        centre = np.r_[origin[:2],0.]
        girl, younger = who=='Alsu',variant=='Kid'
        base = _col('452c23' if girl else '775638' if younger else '37271d')
        for lod in (0,1):
            hair = _Hair(lod==0)
            _crown(hair,girl,younger,base)
            if girl:
                _girl(hair,base)
            else:
                _boy(hair,base,younger)
            part = variant+'Hair'
            name = f'{who}_{part}_LOD{lod}'
            if name not in nodes:
                nodes[who+'_Rig']['children'].append(len(d['nodes']))
                nodes[name] = dict(name=name,skin=donor['skin'],mesh=len(d['meshes']))
                d['nodes'].append(nodes[name])
                d['meshes'].append(dict(name=name))
            d['meshes'][nodes[name]['mesh']]['primitives'] = [hair.build(centre,material,put)]
            if girl:
                # The other women on this rig have longer chestnut waves.
                bob = _Hair(lod==0)
                brown = _col('543121')
                _crown(bob,True,False,brown)
                _girl(bob,brown,slides=False)
                for p,*_ in bob.sheets:
                    drop = _smooth((14-p[:,1])/78)
                    p[:,0] *= .966+.066*drop
                    p[:,1] -= drop*41
                    p[:,2] -= 3+drop*6
                mesh = d['meshes'][nodes[f'Alsu_Hair_LOD{lod}']['mesh']]
                mesh['primitives'] = [bob.build(centre+[0,.006,0],material,put)]
