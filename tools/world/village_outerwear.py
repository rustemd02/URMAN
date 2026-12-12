"""Alsu's street costume. All sections use the shared rig's bind metres."""
import numpy as np
from village_tailor import _Piece, _arms, _legs, _mix, _shoe, _spine

def _jacket(joints, count, shell, leather, lining, knit, brass):
    near = count >= 24
    _arms(shell, leather, joints, count//2, .034, 'suede')
    # Darted side seams, pressed waist, front and back depths, zipper line.
    # Work in the upper chest's frame rather than scaling the whole figure.
    profile = np.array([
        [.944, .183, .134, .143, .060], [.970, .172, .127, .136, .052],
        [1.01, .152, .113, .122, .045], [1.055,.140,.106,.108,.042],
        [1.097,.137,.103,.101,.042], [1.138,.144,.105,.106,.050],
        [1.176,.151,.117,.110,.062], [1.214,.157,.133,.116,.077],
        [1.257,.161,.140,.119,.078], [1.293,.163,.136,.120,.074],
        [1.340,.171,.118,.115,.068], [1.376,.174,.104,.104,.064],
        [1.414,.161,.097,.097,.057], [1.439,.116,.089,.090,.042],
        [1.455,.077,.075,.075,.032]])
    def cut(y,i):
        return np.interp(y,profile[:,0],profile[:,i])
    def edge(y):
        return np.arcsin(cut(y,4)/cut(y,1))

    def point(t,y,extra=0,under=False):
        a,b = np.sin(t), np.cos(t)
        x = cut(y,1)
        depth = cut(y,2 if b>0 else 3)
        centre = np.interp(y,[.94,1.08,1.23,1.32,1.46],[-.029,-.021,-.014,-.023,-.038])
        # Tension runs from the raised collar to the waist, then out to
        # the hip. The two sides of the open jacket settle independently.
        folds = .0038*np.sin(72*y+5*a)*np.exp(-((y-1.071)/.098)**2)
        folds += .0046*np.sin(46*y-5*b)*a*a*np.exp(-((y-1.186)/.13)**2)
        folds += .0031*np.cos(11*t+4*y)*np.exp(-((y-.982)/.058)**2)
        folds += .0026*np.cos(8*t-3*y)*np.exp(-((y-1.31)/.107)**2)
        # Smooth centre line of the knit, a little ease over the bust.
        folds += .008*np.exp(-((abs(a)-.44)/.28)**2-((y-1.26)/.061)**2)*max(0,b)
        if under:
            folds *= .7
            extra -= .016 + .012*np.clip((1.06-y)/.08,0,1)
        h = y-.016*a*a*np.clip((y-1.32)/.07,0,1)
        h += (.013*a*a+.009*b+.005*a)*np.clip((1.052-y)/.111,0,1)
        return ((a*(x+folds+extra),h,centre+b*(depth+folds+extra)),_spine(y,joints))

    heights = sorted(set(profile[:,0])|{.95,.968,.974})
    if near:
        heights = sorted(heights+[(a+b)/2 for a,b in zip(heights,heights[1:]) if b-a>.021])
    def row(y,extra=0):
        return [point(t,y,extra) for t in np.linspace(edge(y),2*np.pi-edge(y),count+1)]
    shell.panel([row(.956,-.019),row(.944,-.014)]+[row(y) for y in heights]+[row(1.452,-.032)])
    leather.panel([row(y,lift) for y,lift in ((.944,-.002),(.945,.002),(.965,.003),(.970,-.002))])

    # The inset top continues behind both lapels and tucks inside the jeans.
    angles = np.arange(count)*2*np.pi/count
    rows = []
    for u in np.linspace(0,1,25 if near else 13):
        r = []
        for t in angles:
            top = 1.458-.146*max(0,np.cos(t))**4*(1-.66*abs(np.sin(t)))
            y = .991+(top-.991)*u
            r.append(point(t,y,under=True))
        rows.append(r)
    lining.panel(rows,circular=True)
    # Ribbing at the sweetheart-shaped opening.
    knit.panel([[point(t,1.458-.146*max(0,np.cos(t))**4*(1-.66*abs(np.sin(t)))+dy,
                       lift,True) for t in angles]
                for dy,lift in ((-.019,-.002),(-.016,.002),(0,.003),(-.002,-.005))],circular=True)
    for side in (-1,1):
        def trim(y,dx,lift):
            return point(side*(edge(y)+dx/cut(y,1)),y,lift)
        leather.panel([[trim(y,q,h) for q,h in ((0,-.021),(-.002,.004),(.007,.007),(.018,.004),(.02,0))]
                       for y in heights],invert=side<0)
        # Fold-back lapel with a staggered notch.
        lapel = [(1.157, .012), (1.241,.031), (1.307,.049),(1.347,.059),
                 (1.355,.035),(1.368,.062),(1.400,.052),(1.435,.031)]
        shell.panel([[trim(y,w*q,lift) for q,lift in ((.09,.006),(.24,.016),(.88,.017),(1,.011),(.95,.004))]
                     for y,w in lapel],invert=side<0)
        # Diagonal bound pocket, leather slider tab, shaped princess seam.
        ys = np.linspace(.985,1.083,12 if near else 5)
        leather.panel([[point(side*(.62+3.46*(y-.985)+q),y,h)
                        for q,h in ((-.064,-.002),(-.046,.005),(.045,.006),(.062,-.002))]
                       for y in ys],invert=side<0)
        if near:
            brass.panel([[trim(y,dx,.008) for dx in (.002,.005)] for y in heights if y<1.261],invert=side<0)
            brass.panel([[point(side*(.62+3.46*(y-.985)+q),y,.0064) for q in (-.011,.011)]
                         for y in ys],invert=side<0)
            for theta in (1.234,2.38):
                shell.panel([[point(side*(theta+.13*np.cos(y*13)+q),y,h)
                              for q,h in ((-.031,-.001),(0,.0027),(.031,-.001))]
                             for y in heights if .965<=y<=1.38],invert=side<0)
            for y in (1.319,1.385):
                brass.panel([[trim(y+rad*np.sin(t),.027+rad*np.cos(t),lift) for t in angles[::4]]
                             for rad,lift in ((.007,.014),(.006,.019),(.0001,.020))],circular=True)
        if side==1:
            brass.panel([[trim(y,q,.010) for q in (-.004,.008)] for y in (.976,1.001)])

def _scarf(wool, stripe, joints, count):
    # A biased wool wrap. Folds follow the loop down to the sternum, the
    # trailing end falls across the left lapel, and it has a turned edge.
    angles = np.arange(count)*2*np.pi/count
    def loop(t,f):
        front = max(0,np.cos(t))**1.5
        y = 1.408+.096*f - (.091-.061*f)*front + .019*np.sin(t+.72*f)
        r = .112-.025*f+.017*np.sin(np.pi*f)+.005*np.sin(5*np.pi*f+1.4*np.sin(t))+.006*np.sin(t*3+f)
        z = -.036+np.cos(t)*(r+(.070-.042*f)*front)
        return ((np.sin(t)*r-.013*front,y,z),_spine(y,joints))
    def fold_under(t,scale,dy):
        (x,y,z),skin=loop(t,0)
        return ((x*scale,y+dy,(z+.036)*scale-.036),skin)
    wool.panel([[fold_under(t,k,dy) for t in angles] for k,dy in ((.55,.026),(.83,.006),(.93,-.001))]
               +[[loop(t,f) for t in angles] for f in np.linspace(0,1,20 if count>=24 else 10)],circular=True)
    wool.panel([[loop(t,1) for t in angles],
                [((np.sin(t)*.034,1.460,-.047+.036*np.cos(t)),_spine(1.461,joints)) for t in angles]],circular=True)
    # The broad end is supported over the jacket, not suspended from the head.
    def end(u,v,offset=0):
        y = 1.394-.287*v+.011*u
        x = .060+.039*np.sin(2.33*v)+.032*u+.008*np.sin(5*v+u)
        z = np.interp(v,[0,.25,.48,.67,.91,1],[.091,.139,.133,.107,.079,.075])
        z += .0038*np.sin(5*u+3*v)-.023*u+offset
        z += .014*np.exp(-((v-.138)/.067)**2)
        return ((x,y,z),_spine(y,joints))
    us=np.linspace(-1,1,13 if count>=24 else 7)
    wool.panel([[end(u,v) for u in us] for v in np.linspace(0,1,21 if count>=24 else 10)],invert=True)
    for start in (.857,.907,.936):
        stripe.panel([[end(u,v,.0015) for u in us] for v in (start,start+.012)],invert=True)
    if count>=24:
        for u in us:
            wool.panel([[end(q,v) for q in (u-.042,u+.042)] for v in (1,1.053+.025*np.sin(17*u))],invert=True)

def _shaft(boot,band,joints,side,count):
    ankle = 57 if side==1 else 62
    foot,knee = joints[ankle],joints[ankle-1]
    angles = np.arange(count)*2*np.pi/count
    def section(y,rx,rz):
        c = foot + (knee-foot)*(y-foot[1])/(knee[1]-foot[1])
        def sample(t):
            f=.0035*np.cos(4*t+97*y)*np.exp(-((y-.177)/.042)**2)
            z=c[2]-.011*np.exp(-((y-.354)/.068)**2)
            return ((c[0]+(rx+f)*np.sin(t),y+f,z+(rz+f)*np.cos(t)),_mix(ankle,ankle-1,(y-foot[1]+.022)/.072))
        return [sample(t) for t in angles]
    boot.panel([section(*s) for s in [
        (.091,.043,.045),(.125,.047,.058),(.141,.049,.059),(.155,.052,.061),(.171,.049,.058),
        (.184,.051,.056),(.208,.046,.054),(.25,.048,.057),(.298,.055,.064),
        (.338,.061,.071),(.38,.063,.071),(.416,.062,.07),(.425,.062,.07),(.423,.051,.059)]],circular=True)
    for y,r in ((.156,.053),(.398,.064)):
        band.panel([section(y+dy,r+w,r+.009+w) for dy,w in ((0,-.002),(.003,.002),(.018,.002),(.021,-.002))],circular=True)

def dress_alsu(joints,x,lod,garment,put,fabric,soles):
    count=40 if lod==0 else 16
    def put_on(name,*pieces):
        garment('Alsu','Lead'+name,lod,[piece.mesh(put,fabric(colour)) for piece,colour in pieces if piece.v])
    outer,facing,top,welt,brass,wool,stripe = [_Piece(x) for _ in range(7)]
    _jacket(joints,count,outer,facing,top,welt,brass)
    _scarf(wool,stripe,joints,count)
    put_on('Coat',(outer,'283337'),(facing,'182126'))
    put_on('CoatSkirt',(top,'683743'),(welt,'482633'))
    put_on('Sash',(wool,'ab4529'),(stripe,'db9563'),(brass,'b88d55'))
    trousers,seams=_Piece(x),_Piece(x)
    _legs(trousers,seams,joints,28 if lod==0 else 14,'slim',.174,.990)
    put_on('Trousers',(trousers,'26354a'),(seams,'36455a'))
    for side,label in ((1,'BootLeft'),(-1,'BootRight')):
        boot,sole=_Piece(x),_Piece(x)
        _shoe(boot,sole,joints,side,soles[label],False,count,style='suede')
        _shaft(boot,sole,joints,side,count)
        put_on(label,(boot,'503329'),(sole,'281e1d'))
