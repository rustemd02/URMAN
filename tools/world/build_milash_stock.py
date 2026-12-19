"""Pack commissioned, single-product frontal photographs as GLBs in metres.

Usage: python3 tools/world/build_milash_stock.py /path/to/Milash
The art directory contains original PNGs under single/ and optional Tatar
replacements under tat/. Matching photo_wraps/<key>.png contains the rear
and both side continuations in one ImageGen sheet per product. Keep these masters and their prompts outside the game.
Requires NumPy, Pillow and SciPy. The JPEG stream is the embedded glTF texture.
"""
import io
import json
import math
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage
import milash_print

root = Path(__file__).resolve().parents[2]
art = Path(sys.argv[1])
dest = root / 'game/assets/generated/milash'
dest.mkdir(exist_ok=True)
# Sections correspond to the display order. Physical sizes (long side in cm),
# packed mass in grams and the contour family are independent of label artwork.
sections = [
    ('01-drinks', 'Идел|Фанта|Пепси|Спрайт|Тархун|Дюшес|Квас|Су',
     'rrrrrrrr', [29,23,23,23,25,25,29,22], [1040,528,528,528,728,728,1040,520]),
    ('02-dairy', 'Сөт 2,5%|Сөт 3,2%|Кефир|Катык|Ряженка|Эремчек|Атланмай|Каймак',
     'pbrrrbbr', [22,23,24,13,18,13,11,11], [910,1050,930,470,522,210,187,317]),
    ('05-frozen', 'Туңдырма|Таяктагы туңдырма|Шоколадлы туңдырма|Каймаклы туңдырма|Итле пилмән|Чияле пилмән|Манты|Яшелчәләр',
     'pprbppbp', [14,18,19,15,23,22,19,21], [85,80,105,208,820,460,620,410]),
    ('03-bakery', 'Батон|Арыш ипие|Күмәч|Кипкән түгәрәкләр|Өчпочмак|Элеш|Гөбәдия|Кыстыбый',
     'ppppbbbb', [29,19,18,21,19,15,18,19], [408,610,356,259,220,190,370,310]),
    ('04-sweets', 'Чәкчәк|Талкыш кәләвә|Кош теле|Бавырсак|Конфет|Вафли|Ирис|Зефир',
     'bbppbbbb', [17,16,19,22,18,16,13,17], [315,198,160,262,220,140,170,235]),
    ('06-tools', 'Изоляция тасмасы|Кесә фонаре|Батарейкалар|Канистр|Балта|Чүкеч|Кадаклар|Эш перчаткалары',
     'fffbffbp', [12,19,12,29,30,30,13,23], [60,220,105,470,960,555,510,90]),
    ('16-school', 'Дәфтәр|Елга буенда|Көндәлек|Каләмнәр|Карандашлар|Җилем|Сызгыч|Калькулятор',
     'fffffrff', [21,21,22,20,19,13,30,14], [56,90,260,32,115,98,35,102]),
    ('10-pantry', 'Карабодай|Макарон|Токмач|Дөге|Он|Көнбагыш мае|Тоз|Шикәр',
     'ppppbrbp', [18,22,20,20,25,29,14,18], [810,465,255,908,2020,957,1015,1012]),
    ('11-tins', 'Сыер ите|Куертылган сөт|Яшел борчак|Сайра|Кура җиләге кайнатмасы|Тозлы кыяр|Ташкабак икрасы|Борычлы лечо',
     'rrrrrrrr', [10,10,11,10,12,17,13,14], [389,426,464,268,542,920,710,730]),
    ('17-home', 'Кер юу порошогы|Хуҗалык сабыны|Савыт-саба губкасы|Савыт юу сыекчасы|Шырпы|Шампунь|Капкачлар|Чүп капчыклары',
     'bbbrbrrr', [19,10,17,23,6,21,9,16], [465,205,58,537,12,434,153,154]),
    ('18-tea', 'Кара чәй|Каһвә|Цикорий|Какао|Мәтрүшкә|Көнбагыш|Ванильле сохари|Шахмат печеньесы',
     'brpbpppb', [13,15,18,14,17,19,21,16], [114,249,95,115,49,126,262,189]),
    ('19-idel', 'Идел|Идел|Идел|Идел', 'rrrr', [28,20,30,12], [1042,560,1550,345]),
]
supplies = {'06-tools-2': 'batteries', '17-home-4': 'matches', '18-tea-0': 'tea'}


def profile(image, family):
    rgb = np.asarray(image).astype(np.int16)
    h, w = rgb.shape[:2]
    base = np.median(rgb[::16, :7], axis=(0, 1))
    mask = np.max(np.abs(rgb - base), axis=2) > 31
    mask = ndimage.binary_closing(mask, iterations=4)
    labels, _ = ndimage.label(mask)
    region = labels == (1 + np.argmax(np.bincount(labels.ravel())[1:]))
    left = region.argmax(axis=1)
    right = w - np.flip(region, axis=1).argmax(axis=1) - 1
    rows = np.flatnonzero(region.sum(axis=1) > w * .032)
    if len(rows) < .13*h:
        raise ValueError('Silhouette is incomplete')
    # Trace the object, suppressing single-pixel specular highlights.
    left, right = (ndimage.median_filter(v[rows], 11) for v in (left, right))
    n = 30 if family == 'r' else 17
    t = np.linspace(0, 1, n)
    t = (1 - np.cos(t * np.pi)) / 2
    idx = np.clip(np.round((len(rows)-1) * (.991 - .982*t)).astype(int), 0, len(rows)-1)
    y = rows[idx]
    lo, hi = left[idx], right[idx]
    wid = float(hi.max() - lo.min())
    height = float(y[0] - y[-1])
    center = (hi.max()+lo.min())/2
    return t, (lo-center)/wid, (hi-center)/wid, y/h, center/w, wid/w, wid/height



def moulded(image, key, span):
    """Relief in measured front UV coordinates. The product and its carrier
    are one rigid mesh but have separate profiles, undersides and edge loops."""
    pastries = {
        '03-bakery-2': (.030,.025,.974,.964),
        '03-bakery-4': (.026,.069,.957,.939),
        '03-bakery-5': (.058,.036,.932,.964),
        '03-bakery-6': (.069,.024,.923,.970),
        '03-bakery-7': (.070,.060,.920,.945),
        '04-sweets-0': (.192,.035,.795,.951),
        '04-sweets-1': (.061,.077,.930,.927),
        '05-frozen-6': (.046,.175,.958,.823),
        '20-range-6': (.030,.079,.965,.918),
        '20-range-9': (.032,.070,.964,.932),
        '22-it-0': (.014,.010,.986,.984),
    }
    cards = {
        '06-tools-0': (.081,.095,.913,.928),
        '06-tools-1': (.223,.054,.775,.945),
        '06-tools-2': (.109,.086,.878,.944),
        '06-tools-4': (.201,.026,.794,.974),
        '06-tools-5': (.228,.025,.770,.974),
    }
    if key not in pastries and key not in cards:
        return None
    x0,y0,x1,y1 = (cards if key in cards else pastries)[key]
    aspect = image.width * (x1-x0) / (image.height * (y1-y0))
    h = min(span, span / aspect, .186 / aspect)
    w = h * aspect
    positions, uv, indices = [], [], []

    def loop(cx, cy, rx, ry, p=1, n=24):
        a = np.arange(n)*np.pi*2/n
        def curve(x):
            return np.sign(x) * np.where(np.abs(x)<1e-7, 0, np.abs(x))**p
        return np.column_stack((cx+rx*curve(np.cos(a)),cy-ry*curve(np.sin(a))))

    def layer(points, profile, centre=None, fluting=0):
        points = np.asarray(points, dtype=float)
        if centre is None:
            centre = points.mean(0)
        if np.sum(points[:,0]*np.roll(points[:,1],-1)-points[:,1]*np.roll(points[:,0],-1))>0:
            points = points[::-1]
        n = len(points)
        def vertex(pt,z,tex):
            positions.append([w*((pt[0]-x0)/(x1-x0)-.5),h*(y1-pt[1])/(y1-y0),z*.001])
            uv.append(tex)
        first = len(positions)
        for j,(scale,z) in enumerate(profile):
            start = len(positions)
            for i,pt in enumerate(points):
                v = centre + (pt-centre)*scale
                # A rolled edge uses edge colour rather than repeating the front.
                tex = pt if j<2 and len(profile)>3 else v
                vertex(v,z+(i%2)*fluting if j==len(profile)-2 else z,tex)
                if j:
                    a,b = start+i,start+(i+1)%n
                    indices.extend([a-n,b-n,a,b-n,b,a])
        for end,z,front in [(first,profile[0][1],False),(start,profile[-1][1],True)]:
            v = len(positions)
            vertex(centre,z,centre if front else points[0])
            for i in range(n):
                a,b=end+i,end+(i+1)%n
                indices.extend([a,b,v] if front else [b,a,v])

    cx,cy,rx,ry = (x0+x1)/2,(y0+y1)/2,(x1-x0)/2,(y1-y0)/2
    if key in cards:
        layer(loop(cx,cy,rx,ry,.115),[(.99,0),(1,.5),(.998,2)])
        if key=='06-tools-4':
            layer([[.531,.268],[.666,.272],[.62,.49],[.637,.77],[.606,.906],
                   [.544,.907],[.487,.884],[.532,.731],[.518,.531]],
                  [(.95,1),(1,10),(.97,23),(.86,29),(.54,32)])
            layer([[.3,.213],[.554,.243],[.559,.335],[.301,.415],[.265,.365],[.268,.252]],
                  [(.92,1),(1,6),(.98,24),(.89,29),(.72,30)])
            layer([[.507,.243],[.677,.242],[.694,.254],[.69,.314],[.492,.318]],
                  [(.97,1),(1,5),(1,34),(.89,37)])
        elif key=='06-tools-5':
            layer(loop(.481,.594,.051,.365,.15),[(.97,1),(1,9),(.98,21),(.79,26),(.52,28)])
            layer([[.277,.223],[.355,.22],[.388,.232],[.51,.218],[.72,.252],
                   [.72,.265],[.533,.29],[.373,.278],[.277,.284]],
                  [(.99,1),(1,5),(1,27),(.93,31)])
        elif key=='06-tools-2':
            for i in range(4):
                layer(loop(.243+i*.173,.652,.079,.155,.14),[(.92,1),(1,7),(.74,12),(.39,15)])
        elif key=='06-tools-1':
            layer(loop(.504,.656,.093,.194,.22),[(.91,1),(1,12),(.87,22),(.54,28)])
            layer(loop(.507,.387,.136,.083,.32),[(.87,1),(1,17),(.85,31),(.49,36)])
        else:
            layer(loop(.5,.60,.353,.237),[(.97,1),(1,4),(1,20),(.95,23),(.54,23),(.50,20),(.46,2)])
    elif key=='03-bakery-2':
        layer(loop(cx,cy,rx,ry),[(.86,0),(1,20),(.89,35)])
        for a in range(7):
            x = .5 if a==6 else .5+.304*np.cos(np.pi*(a+.5)/3)
            y = .5 if a==6 else .5+.31*np.sin(np.pi*(a+.5)/3)
            layer(loop(x,y,.173,.166,n=14),[(.87,19),(1,32),(.85,48),(.51,57)])
    elif key in ('03-bakery-5','03-bakery-6','04-sweets-0'):
        if key=='03-bakery-5':
            layer(loop(cx,cy,rx,ry,.19),[(.96,0),(1,2),(.90,6)])
        else:
            layer(loop(cx,cy,rx,ry,n=48),[(.91,0),(.96,4),(1,12),(.98,17),(.81,12)],fluting=1.6)
        profile = [( .85,4),(1,15),(.986,31),(.92,43),(.79,48),(.69,42),(.38,49),(.18,55)]
        if key=='04-sweets-0':
            profile = [(.86,5),(1,18),(1,35),(.93,43),(.81,50),(.45,55)]
        layer(loop(cx,cy,rx*.89,ry*.89,n=40),profile,fluting=2)
    elif key=='22-it-0':
        layer(loop(cx,cy,rx,ry,.24,32),[(.87,0),(.90,5),(.974,72),(1,76),(.997,80),(.93,81),(.86,84)])
        for x,y,r,s in [(.24,.22,.21,.17),(.70,.19,.22,.145),(.475,.494,.32,.151),
                        (.27,.782,.19,.15),(.718,.765,.19,.163)]:
            layer(loop(x,y,r,s,.74,14),[(1,78),(.88,85),(.53,89)])
    else:
        z = 34 if key.startswith(('20-range','04-sweets')) else 12
        layer(loop(cx,cy,rx,ry,.25,32),[(.9,0),(.93,3),(.97,z-3),(1,z),(.999,z+3),(.943,z+4),(.905,z-1)])
        if key=='03-bakery-4':
            for vertices,centre in [([(.071,.781),(.373,.145),(.558,.834)],(.320,.524)),
                                    ([(.433,.262),(.851,.181),(.67,.855)],(.721,.488))]:
                # Three raised folds end at a recessed triangular opening.
                a=np.asarray(vertices)
                points=[a[i]*(1-u)+a[(i+1)%3]*u for i in range(3) for u in (.045,.15,.32,.5,.68,.85,.955)]
                layer(points,[(.91,7),(1,16),(.96,28),(.81,37),(.43,46),(.23,49),(.19,35)],np.array(centre),2)
        elif key=='03-bakery-7':
            for i in range(3):
                y = .34+i*.19
                a = np.linspace(0,np.pi,19)
                r = .22+i*.058
                layer(list(zip(.50+r*np.cos(a),y+.126-.303*np.sin(a))),
                      [(1,6+i*10),(1,13+i*10),(.92,18+i*10),(.56,23+i*10)])
        else:
            # The sealed top label on the honey sweets is perfectly flat.
            # Do not raise the lettering into the shape of the food beneath.
            if key=='20-range-6':
                layer(loop(cx,cy,rx*.92,ry*.92,.29),[(.985,z-5),(1,z+4),(.93,z+8)])
            # Small individual domes under taut foil.
            cols,rows= (3,2) if key in ('05-frozen-6','04-sweets-1') else (4,4)
            xstart = .48 if key=='20-range-9' else .107
            xend = .723 if key=='04-sweets-1' else .89
            for i in range(cols):
                for j in range(rows):
                    x = xstart+(i+.5)*(xend-xstart)/cols
                    y = .241+(j+.5)*.51/rows if key=='05-frozen-6' else .14+(j+.5)*.72/rows
                    if key=='20-range-6' or (key=='05-frozen-6' and i==0 and j==0):
                        continue
                    layer(loop(x,y,(xend-xstart)*.45/cols,.225/rows if key=='05-frozen-6' else .314/rows,.65,10),
                          [(1,z-2),(.97,z+6),(.61,z+(24 if rows==2 else 11))])
    pos = np.asarray(positions)
    pos[:,2] -= (pos[:,2].max()+pos[:,2].min())*.5
    pos[:,1] -= pos[:,1].min()
    return finish(pos, uv, indices)


def solid(image, family, span, key):
    custom = moulded(image, key, span)
    if custom is not None:
        return custom
    t, left, right, v, cx, extent, aspect = profile(image, family)
    # On a near-white wrapper the blue lettering may be the largest connected
    # component. Explicitly register such packages by their outer heat seals.
    frames = {
        '05-frozen-3': (.044,.335,.952,.701,1),
        '04-sweets-7': (.028,.084,.962,.930,1),
        '20-range-0': (.065,.071,.928,.948,.895),
        '17-home-0': (.086,.112,.909,.906,1),
        '10-pantry-1': (.111,.037,.887,.955,.92),
        '16-school-3': (.317,.049,.677,.952,1),
    }
    if key in frames:
        l, top, r, base, waist = frames[key]
        assert 0 < l < r < 1 and 0 < top < base < 1
        cx,extent=(l+r)/2,r-l
        v=base-t*(base-top)
        aspect=extent*image.width/((base-top)*image.height)
        right=.5*(1-(1-waist)*np.sin(t*np.pi)**.75)
        left=-right
    if key=='16-school-5':
        # Spout, red collar, shoulders and the white barrel of PVA.
        v=np.array([.954,.939,.917,.82,.71,.64,.59,.56,.52,.45,.421,.399,.381,.36,
                    .347,.34,.312,.24,.231,.225,.21,.20,.194,.177,.121,.073,.06])
        t=(v[0]-v)/(v[0]-v[-1])
        right=np.array([.42,.479,.5,.5,.5,.5,.5,.5,.5,.495,.472,.402,.33,.23,.22,
                        .25,.25,.246,.199,.159,.159,.159,.14,.132,.087,.05,.031])
        left=-right
        extent,cx,aspect=.505,.50,.414
    height = min(span, span / aspect, .186 / aspect)
    width = height * aspect
    depth = min(.128, width * dict(r=1., f=.15, b=.55, p=.53)[family])
    if key.startswith('16-school-') and family == 'f':
        depth = [.006,.009,.017,.013,.014,0,.005,.021][int(key[-1])]
    if key.startswith(('03-bakery-', '04-sweets-')) and family == 'b':
        depth = .048
    if key.startswith('06-tools-') and family == 'f':
        depth = .031
    if key=='20-range-7':
        depth=.049
    square = key=='21-utraw-0'
    if square:
        depth=width
        # The ribbed cap is round, the shoulder transitions into a square.
        v=np.array([.985,.973,.959,.919,.900,.851,.72,.56,.37,.268,.252,.237,.223,.201,
                    .176,.153,.146,.124,.119,.114,.111,.108,.090,.042,.022,.017])
        t=(v[0]-v)/(v[0]-v[-1])
        right=np.array([.43,.485,.5,.5,.486,.486,.486,.486,.486,.486,.5,.495,.478,.421,.346,
                        .266,.229,.226,.272,.271,.257,.267,.267,.267,.254,.222])
        left=-right
        extent,cx=.465,.5
    if key in ('05-frozen-0','05-frozen-1','05-frozen-5'):
        # The transparent seams often merge with the background. Register
        # these foil edges directly to the print, never to stray highlights.
        l,r,top,base,ratio,depth = {
            '05-frozen-0': (.235,.765,.032,.968,[1,.89,.76,.83,.94,1],.062),
            '05-frozen-1': (.298,.702,.036,.966,[1,.89,.85,.85,.89,1],.034),
            '05-frozen-5': (.129,.867,.052,.945,[1,.94,.90,.91,.94,1],.071)
        }[key]
        t=np.linspace(0,1,25)
        v=base-t*(base-top)
        extent,cx=r-l,(l+r)/2
        width=height*extent*image.width/((base-top)*image.height)
        right=np.interp(t,np.linspace(0,1,len(ratio)),ratio)*.5
        left=-right
    if key=='20-range-0': depth=.061
    if key in ('05-frozen-4','05-frozen-7','20-range-8'): depth=.069
    if key=='05-frozen-3': depth=.043
    if key=='10-pantry-1': depth=.062
    if key=='17-home-0': depth=.048
    rings = 24 if square else 20 if family == 'r' else 16 if family=='p' else 12
    power = dict(r=1, f=.19, b=.23, p=.63)[family]
    angle = np.arange(rings) * 2 * np.pi / rings
    def shape(a):
        return np.sign(a) * np.where(np.abs(a)<1e-7, 0, np.abs(a))**power
    positions, uv, indices = [], [], []
    for j, k in enumerate(t):
        radius = (right[j]-left[j])*.5
        mid = (right[j]+left[j])*.5
        if family == 'r' or square:
            mid = 0
        if square:
            power = np.interp(k,[0,.77,.867,1],[.20,.2,1,1])
        # Heat seals taper into the filled part of flexible bags.
        thick = 2*radius if family == 'r' or square else 1
        if family=='p':
            # Compress the heat-sealed edges. Wrinkles die out over the fill.
            edge = min(k,1-k)
            thick = np.interp(edge,[0,.043,.095,.17,.34,.5],[.045,.085,.58,.86,.98,1])
            if key=='05-frozen-0':
                thick *= np.interp(k,[0,.11,.44,.69,.79,.87,1],[.9,.75,.88,1,.95,.77,.19])
        for i, (sx, sz) in enumerate(zip(shape(np.sin(angle)), shape(np.cos(angle)))):
            z=depth*.5*sz*thick
            if family=='p':
                z+=.0019*np.sin(sx*14.5+2*k)*(1-.70*thick)
                if key=='05-frozen-5' and .11<k<.42 and sz>0:
                    z+=.0023*np.cos(k*48+sx*5)*np.sin(sx*10)*sz
            positions.append([width*(mid+sx*radius), height*k, z])
            # Use edge print on rear panels, without mirroring the front wordmark.
            u = sx if sz >= -.0001 else (.87 + sx*.09)
            uv.append([cx + extent*((right[j]+left[j])*.5 + radius*u*.967), v[j]])
            if j:
                a = (j-1)*rings+i
                b = (j-1)*rings+(i+1)%rings
                indices += [a,b,a+rings,b,b+rings,a+rings]
    for j in [0,len(t)-1]:
        base = len(positions)
        for i in range(rings):
            positions.append(positions[j*rings+i])
            uv.append([cx+extent*(left[j]+right[j])*.5, v[j]])
        for i in range(1,rings-1):
            tri = [base,base+i,base+i+1]
            indices.extend(tri if j else tri[::-1])
    output = finish(positions,uv,indices)
    if square:
        # Split UVs on the four shoulders of the label. Continue the blue river
        # bank around both sides, with the original branding on the reverse too.
        return water_print(output)
    return output


def water_print(data):
    pos,normals,uv,faces=data
    p,n,tex=pos.tolist(),normals.tolist(),uv.tolist()
    split={}
    for face in faces:
        tri=pos[face]
        centre=tri.mean(0)
        if abs(centre[1]-.087)>.078:
            continue
        if abs(centre[0])>abs(centre[2]):
            side=1 if centre[0]>0 else -1
        elif centre[2]<0:
            side=2
        else:
            continue
        for i,k in enumerate(face):
            tag=(int(k),side)
            if tag not in split:
                x,y,z=pos[k]
                u,v=uv[k]
                if .25<v<.91:
                    if side==2:
                        u=.5-x/.065*.45
                    else:
                        u=.545-side*z/.065*.245
                        v=.507+.46*(v-.25)
                elif side==2:
                    u=1-u
                split[tag]=len(p)
                p.append(pos[k]); n.append(normals[k]); tex.append([u,v])
            face[i]=split[tag]
    return np.array(p,dtype='<f4'),np.array(n,dtype='<f4'),np.array(tex,dtype='<f4'),faces


def finish(positions,uv,indices):
    pos = np.array(positions,dtype='<f4')
    faces = np.array(indices,dtype='<u2').reshape(-1,3)
    a,b,c = pos[faces].transpose(1,0,2)
    normals = np.zeros_like(pos)
    cross = np.cross(b-a,c-a)
    for i in range(3):
        np.add.at(normals, faces[:,i], cross)
    normals /= np.linalg.norm(normals, axis=1)[:,None]
    assert np.isfinite(normals).all() and np.ptp(pos,axis=0).min() > .001
    return pos,normals,np.array(uv,dtype='<f4'),faces


def glb(key, file, family, length, index, sheet_path):
    image = Image.open(file).convert('RGB')
    pos,normals,uv,faces = solid(image, family, length*.01, key)
    limits = np.array([.1861,.3001,.1281])
    if not (np.ptp(pos,axis=0) <= limits).all() or pos[:,1].min() < -.00001:
        raise ValueError(f"{key} does not fit the basket or belt: {np.ptp(pos,axis=0)}")
    if not np.isfinite(uv).all() or uv.min() < 0 or uv.max() > 1:
        raise ValueError(f"{key} print extends beyond the source photograph")
    # Embed a GPU-sized copy. The unmodified high-resolution master remains in art.
    image.thumbnail((768,768),Image.Resampling.LANCZOS)
    image,(pos,normals,uv,faces)=milash_print.wrap(image,(pos,normals,uv,faces),index,sheet_path,family)
    stream = io.BytesIO()
    image.save(stream, format='JPEG', quality=91, subsampling=0)
    views, acc, data = [], [], bytearray()
    for block in (pos,normals,uv,faces,stream.getvalue()):
        raw = block if isinstance(block, bytes) else block.tobytes()
        views.append(dict(buffer=0,byteOffset=len(data),byteLength=len(raw)))
        data.extend(raw)
        data.extend(bytes(-len(data)%4))
    for i, (array,kind) in enumerate(zip((pos,normals,uv,faces.ravel()),('VEC3','VEC3','VEC2','SCALAR'))):
        acc.append(dict(bufferView=i,componentType=5123 if i==3 else 5126,count=len(array),type=kind))
    acc[0].update(min=pos.min(0).tolist(),max=pos.max(0).tolist())
    doc = dict(asset=dict(version='2.0', generator='URMAN Milash'), scene=0,
        scenes=[dict(nodes=[0])], nodes=[dict(name='Pack',mesh=0)],
        meshes=[dict(name=key,primitives=[dict(attributes=dict(POSITION=0,NORMAL=1,TEXCOORD_0=2),indices=3,material=0)])],
        materials=[dict(name='Print',pbrMetallicRoughness=dict(baseColorTexture=dict(index=0),
            metallicFactor=.04,roughnessFactor=.20 if key=='21-utraw-0' else .28 if family=='r' else .36 if family=='p' or key=='22-it-0' else .58))],
        textures=[dict(source=0)],images=[dict(mimeType='image/jpeg',bufferView=4,name=key)],
        buffers=[dict(byteLength=len(data))],bufferViews=views,accessors=acc)
    header = json.dumps(doc,separators=(',',':')).encode()
    header += b' '*(-len(header)%4)
    packed = struct.pack('<4sIII4s',b'glTF',2,len(header)+len(data)+28,len(header),b'JSON')
    (dest/(key+'.glb')).write_bytes(packed+header+struct.pack('<I4s',len(data),b'BIN\0')+data)
    return np.ptp(pos,axis=0)


def pack_bounds(key):
    # Read the final mesh even if its photo master is absent or unchanged.
    # The generator above writes one Pack primitive, with no node transform.
    path = dest / (key + '.glb')
    with path.open('rb') as source:
        magic, version, total, length, kind = struct.unpack('<4sIII4s', source.read(20))
        if (magic, version, kind) != (b'glTF', 2, b'JSON') or total != path.stat().st_size or length > total - 20:
            raise ValueError(f'Invalid Milash GLB header: {path}')
        doc = json.loads(source.read(length))
    mesh, = doc['meshes']
    primitive, = mesh['primitives']
    position = doc['accessors'][primitive['attributes']['POSITION']]
    low, high = position['min'], position['max']
    if (mesh['name'] != key or position['type'] != 'VEC3' or position['componentType'] != 5126
            or len(low) != 3 or len(high) != 3 or not all(math.isfinite(v) for v in low + high)
            or any(a >= b for a, b in zip(low, high))):
        raise ValueError(f'Invalid Milash POSITION bounds: {path}')
    # Match Godot's float32 position and size, including asymmetric packs.
    size = [b - a for a, b in zip(low, high)]
    values = struct.unpack('<6f', struct.pack('<6f', *low, *size))
    return '        new global::Godot.Aabb(' + ', '.join(f'{v:.9g}f' for v in values) + f'), // {key}'


def generate():
    lines = []
    bounds = []
    # Keep the original SKU order intact. New ranges carry their own scale and mass.
    catalogue = list(sections)
    for group in ('20-range', '21-utraw', '22-it'):
        records = json.loads((art/(group+'.json')).read_text())
        catalogue.append((group, '|'.join(r[5] for r in records), ''.join(r[6] for r in records),
                          [r[7] for r in records], [r[8] for r in records]))
    print_time=Path(milash_print.__file__).stat().st_mtime
    missing = []
    for group,names,families,spans,grams in catalogue:
        listing = art/(group+'.json')
        if (art/'local'/listing.name).exists():
            listing = art/'local'/listing.name
        rows = json.loads(listing.read_text())
        for i, (title,unit,price,origin,*_) in enumerate(rows):
            key = f'{group}-{i}'
            file = art/'tat'/(key+'.png')
            if not file.exists():
                file = art/'single'/file.name
            unit = unit.replace(' шт.', ' данә').replace(' пара', ' пар').replace('листов','бит').replace('цветов','төс').replace('коробок','кап')
            family = families[i]
            if file.exists():
                path = dest/(key+'.glb')
                sheet_path = art/'photo_wraps'/file.name
                sheet_time = sheet_path.stat().st_mtime if sheet_path.exists() else 0
                if not path.exists() or path.stat().st_mtime < max(sheet_time,print_time,listing.stat().st_mtime,file.stat().st_mtime,Path(__file__).stat().st_mtime):
                    dims = glb(key,file,family,spans[i],len(lines),sheet_path)
                    print(key, np.rint(dims*1000).astype(int))
            else:
                missing.append(key)
            values = [supplies.get(key,key),key,names.split('|')[i],title,unit,origin,price,grams[i],family]
            lines.append('        new('+', '.join(json.dumps(x,ensure_ascii=False) for x in values)+'),')
            bounds.append(pack_bounds(key))
    out = root/'game/scripts/MilashStock.cs'
    out.write_text('''// Generated by tools/world/build_milash_stock.py. Order is local, SKU is persisted.
namespace Urman.Godot;

internal sealed record MilashItem(string Sku, string Model, string Name, string Title,
    string Unit, string Origin, int Price, int Grams, string Shape);

internal static class MilashStock
{
    internal static int Count => Items.Length;
    internal static MilashItem Get(int id) => Items[id];
    private static readonly MilashItem[] Items = [
''' + '\n'.join(lines) + '''
    ];

    internal static global::Godot.Aabb Bounds(int id) => PackBounds[id];
    private static readonly global::Godot.Aabb[] PackBounds = [
''' + '\n'.join(bounds) + '\n    ];\n}\n')
    print(len(lines)-len(missing),'models. Missing:',missing)


if __name__ == '__main__':
    generate()
