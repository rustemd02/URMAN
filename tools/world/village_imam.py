"""Timur's chapan and wrapped cap, fitted to the village bind pose."""
import numpy as np


def _headwear(crown, cloth, head, near):
    # The crown follows the hair above the temples. The wrapped cotton
    # sits higher over the brow, with a bias from one side to the other.
    angles = np.arange(48 if near else 20)*2*np.pi/(48 if near else 20)
    def ring(h, radius, depth, bias=0., wave=0.):
        row=[]
        for t in angles:
            s,c=np.sin(t),np.cos(t)
            roll = (.0009*np.cos(5*t+h*95) + .0007*np.sin(9*t-h*41))*wave
            dy = (.010*c + bias*s + wave*(.003*np.sin(3*t+h*46) + .002*np.cos(2*t+h*67))) * min(1.,radius/.05)
            row.append(((s*(radius+roll),head[1]+h+dy,
                         head[2]+.016+c*(depth+roll)),{6:1.}))
        return row

    crown.panel([ring(y,w,d) for y,w,d in [
        (.108,.069,.089),(.127,.089,.115),(.177,.090,.112),
        (.215,.086,.107),(.230,.084,.103),(.234,.081,.099),
        (.236,.072,.089),(.238,.041,.054),(.238,.003,.003)]],circular=True)
    # Close the crown with a shared apex.
    apex=len(crown.v)
    first=apex-len(angles)-1
    crown.panel([[((0.,head[1]+.238,head[2]+.016),{6:1.})]])
    crown.f.extend((first+i,first+i+1,apex) for i in range(len(angles)))

    for i,tilt in enumerate((-.005,.0,.004,.009)):
        h=.122+.017*i
        w=.104+(.001,.005,.004,0.)[i]
        levels=[(-.008,-.020),(-.007,-.006),(-.004,.001),(.000,.001),
                (.003,-.0008),(.005,.0004),(.013,-.002),(.019,-.009),(.020,-.022)]
        if not near:
            levels=[levels[j] for j in (0,2,6,7,8)]
        cloth.panel([ring(h+dy,w+dr,w+dr+.023,tilt,1.) for dy,dr in levels],circular=True)


def _slip_on(piece, joints, side, bottom, near):
    # One continuous welt and upper, including the 20 mm edge converted
    # into soft indoor footwear by Act1ConnectedWorld.MosqueClothing.
    foot = 57 if side == 1 else 62
    x, ankle, z = joints[foot]
    angles = np.arange(32 if near else 16)*2*np.pi/(32 if near else 16)
    def ring(h, width, heel, toe):
        row = []
        throat = np.clip((h-.085)/.052,0.,1.)
        for t in angles:
            s,c = np.sin(t),np.cos(t)
            f = .5+.5*np.sign(c)*abs(c)**.82
            dx = width*np.sign(s)*abs(s)**.78
            arch = (.15-.06*side*s)*np.exp(-((f-.37)/.19)**2)
            dx *= 1+(1-throat)*(.067*c-arch)
            dz = heel + f*(toe-heel)
            row.append(((x+dx,bottom+h,z+dz),{foot:1-throat*.32,foot-1:throat*.32}))
        return row
    rows = [(0.,.071,-.069,.186),(.004,.075,-.071,.188),
            (.020,.075,-.071,.188),(.024,.071,-.069,.185),
            (.041,.071,-.070,.180),(.055,.069,-.068,.158),
            (.068,.064,-.066,.120),(.094,.057,-.064,.084),
            (.118,.052,-.057,.066),(.142,.050,-.052,.055),
            (.146,.047,-.050,.051),(.146,.039,-.042,.044)]
    piece.panel([ring(*r) for r in rows],circular=True)
    centre=len(piece.v)
    piece.panel([[((x,bottom,z+.051),{foot:1.})]])
    piece.f.extend((i+1,i,centre) for i in range(len(angles)))


def dress(joints,x,lod,mesh,arr,put,fabric,Piece):
    """Replace the previous short jacket and hat, keeping the leg rig."""
    from village_tailor import _arms, _spine

    near = lod == 0
    count = 48 if near else 20
    hip,knee,ankle,neck = joints[[1,56,57,5],1]
    hem = ankle+.088
    coat,skirt,cuffs,trim,gold,lapel,crown,cloth = [Piece(x) for _ in range(8)]
    _headwear(crown,cloth,joints[6],near)
    _arms(coat,cuffs,joints,count//2,.057,"stand")
    # Open the sleeve gradually toward the bound cuff. Keep the elbow
    # centreline and original skeleton weights on both sides.
    for i,point in enumerate(coat.v):
        elbow,hand=joints[9:11] if point[0]>0 else joints[33:35]
        f=(point[0]-elbow[0])/(hand[0]-elbow[0])
        if f<=0: continue
        centre=elbow+(hand-elbow)*f
        ease=.24*np.clip(f/.55,0,1)*np.clip((.87-f)/.16,0,1)
        coat.v[i]=point+(point-centre)*ease

    # Cut the whole length around the same sections. Over the legs, carry
    # each side on its own thigh and shin. The centre folds share both legs.
    levels = np.array([
        (hem,.277,.211,-.069),(knee-.18,.266,.206,-.054),
        (knee,.254,.196,-.037),(hip-.164,.232,.183,-.032),
        (hip,.217,.171,-.028),(hip+.134,.199,.156,-.019),
        (neck-.205,.201,.165,-.019),(neck-.127,.209,.162,-.022),
        (neck-.063,.212,.130,-.032),(neck-.025,.182,.111,-.037),
        (neck+.001,.115,.092,-.041),(neck+.014,.074,.075,-.042)])
    def point(t,y,offset=0):
        s,c=np.sin(t),np.cos(t)
        rx,rz,z=[np.interp(y,levels[:,0],p) for p in levels[:,1:].T]
        reach=np.clip((hip+.1-y)/.83,0,1)
        gather = (.004+.014*reach) * (np.sin(11*t+.8*y)+.55*np.cos(7*t-1.6*y))
        gather *= np.clip(abs(s)*5.,0,1)*np.clip((neck-y)/.18,0,1)
        dr=offset+gather
        drop=.025*s*s*np.clip((y-neck+.17)/.13,0,1)*np.clip((rx-.077)/.09,0,1)
        pos=((rx+dr)*s,y-drop+.006*reach**4*np.cos(5*t),(rz+dr)*c+z)
        if y>=hip:
            return pos,_spine(y,joints)
        leg=np.clip((hip-y)/.21,0,1)
        bend=np.clip((knee+.165-y)/.330,0,1)
        bend=bend*bend*(3-2*bend)
        left=np.clip(.5+2.35*s,0,1)
        if bend==0.:
            weights={1:1-leg,55:leg*left,60:leg*(1-left)}
        else:
            weights={55:left*(1-bend),56:left*bend,60:(1-left)*(1-bend),61:(1-left)*bend}
        return pos,weights

    ts=np.linspace(0,2*np.pi,count+1)
    upper=[hip,hip+.07,hip+.134,hip+.21,neck-.205,neck-.127,
           neck-.063,neck-.025,neck+.001,neck+.014]
    lower=[hem,hem+.012,hem+.055,knee-.18,knee-.092,knee,knee+.092,knee+.16,
           hip-.21,hip-.164,hip-.087,hip]
    coat.panel([[point(t,y) for t in ts] for y in upper])
    skirt.panel([[point(t,hem+.02,-.013) for t in ts],
                 [point(t,hem+.004,-.009) for t in ts]]+
                [[point(t,y) for t in ts] for y in lower])

    # The narrow facing and the edge of the overlap follow every section.
    ys=lower[:-1]+upper
    lapel.panel([[point(u,y,h) for u,h in [(-.090,-.004),(-.085,.005),(-.050,.007),
                                            (.062,.007),(.072,.004),(.074,-.002)]]
                 for y in ys])
    # Both sides of the gold thread share one motion sample. A strip
    # blended all the way across the two shins would fan out on a step.
    def piping(y):
        _,weights=point(-.05,y)
        return [(point(u,y,.0085)[0],weights) for u in (-.060,-.040)]
    gold.panel([piping(y) for y in ys])
    lapel.panel([[point(t,y,r) for t in ts]
                 for y,r in ((hem+.010,.0001),(hem+.015,.002),(hem+.027,.002),(hem+.029,-.001))])
    # Small cloth-covered buttons.
    for y in np.linspace(hip+.08,neck-.119,5):
        trim.panel([[point(u,y+dy,lift) for u in (-r,r)] for dy,r,lift in [
            (-.009,.013,.007),(-.005,.041,.012),(.004,.041,.013),(.009,.013,.007)]])

        if near:
            gold.panel([[point(u,y+dy,.0145) for u in (-r,r)] for dy,r in
                        ((-.003,.010),(0,.018),(.002,.010))])
    # High collar with a narrow turned inner edge and a lower front at
    # the chin. Both rows of gold thread sit on the standing band itself.
    def collar(t,v,dr=0):
        c=np.cos(t)
        rx=.111-.011*v+dr
        rz=.109-.016*v+dr
        return ((rx*np.sin(t),neck-.020+.066*v-.023*max(0,c)**3,joints[5,2]+.009+rz*c),
                {4:.69,5:.31})
    trim.panel([[collar(t,v,r) for t in ts] for v,r in [
        (0,0),(.3,0),(.85,0),(1,0),(1.035,-.005),(1,-.023),(.71,-.033)]])
    for lo,hi in ((.33,.364),(.825,.906)):
        gold.panel([[collar(t,v,.0019) for t in ts] for v in (lo,hi)])
    if near:
        # A running stitch between the piping rows.
        for start in np.arange(0,2*np.pi,.126):
            gold.panel([[collar(start+t,v+.11*t,.0022) for t in (0.,.079)]
                        for v in (.558,.594)])

    for side,arm in [(1,8),(-1,32)]:
        elbow,wrist=joints[arm+1:arm+3]
        tangent=(wrist-elbow)/np.linalg.norm(wrist-elbow)
        rows=[]
        for dx in (-.019,-.014):
            pos=wrist+tangent*dx
            r=np.interp(dx,[-.030,-.009],[1.095,.96])*.057+.0015
            w=(dx+.029)/.072
            rows.append([(pos+[0,r*np.cos(t),r*np.sin(t)],{arm+1:1-w,arm+2:w})
                         for t in ts[::2]])
        gold.panel(rows,invert=side<0)

    def put_pieces(name,pieces):
        mesh(name)['primitives']=[piece.mesh(put,fabric(color)) for piece,color in pieces]
    put_pieces('Hat',[(cloth,'f5eddb'),(crown,'133e30')])
    put_pieces('Coat',[(coat,'164637'),(trim,'103a2d')])
    put_pieces('CoatSkirt',[(skirt,'164637'),(lapel,'113b2e')])
    put_pieces('Sash',[(cuffs,'103a2d'),(gold,'c6a262')])
    for side, label in ((1,'BootLeft'),(-1,'BootRight')):
        boot = mesh(label)
        source = boot['primitives'][0]
        bottom = arr(source['attributes']['POSITION'])[:,1].min()
        shoe = Piece(x)
        _slip_on(shoe, joints, side, bottom, near)
        boot['primitives'] = [shoe.mesh(put,source['material'])]
