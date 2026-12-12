"""Pack commissioned, single-product frontal photographs as GLBs in metres.

Usage: python3 tools/world/build_milash_stock.py /path/to/Milash
The art directory contains original PNGs under single/ and optional Tatar
replacements under tat/. Keep these masters and their prompts outside the game.
Requires NumPy, Pillow and SciPy. The JPEG stream is the embedded glTF texture.
"""
import io
import json
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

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


def solid(image, family, span, key):
    t, left, right, v, cx, extent, aspect = profile(image, family)
    height = min(span, span / aspect, .186 / aspect)
    width = height * aspect
    depth = min(.128, width * dict(r=1., f=.15, b=.55, p=.53)[family])
    if key.startswith('16-school-') and family == 'f':
        depth = [.006,.009,.017,.013,.014,0,.005,.021][int(key[-1])]
    if key.startswith(('03-bakery-', '04-sweets-')) and family == 'b':
        depth = .048
    if key.startswith('06-tools-') and family == 'f':
        depth = .031
    rings = 20 if family == 'r' else 12
    power = dict(r=1, f=.19, b=.23, p=.63)[family]
    angle = np.arange(rings) * 2 * np.pi / rings
    def shape(a):
        return np.sign(a) * np.where(np.abs(a)<1e-7, 0, np.abs(a))**power
    positions, uv, indices = [], [], []
    for j, k in enumerate(t):
        radius = (right[j]-left[j])*.5
        mid = (right[j]+left[j])*.5
        if family == 'r':
            mid = 0
        # Heat seals taper into the filled part of flexible bags.
        thick = 2*radius if family == 'r' else (min(1, .055+min(k,1-k)*7)**.6 if family == 'p' else 1)
        for i, (sx, sz) in enumerate(zip(shape(np.sin(angle)), shape(np.cos(angle)))):
            positions.append([width*(mid+sx*radius), height*k, depth*.5*sz*thick])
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
    pos = np.array(positions,dtype='<f4')
    faces = np.array(indices,dtype='<u2').reshape(-1,3)
    a,b,c = pos[faces].transpose(1,0,2)
    normals = np.zeros_like(pos)
    cross = np.cross(b-a,c-a)
    for i in range(3):
        np.add.at(normals, faces[:,i], cross)
    normals /= np.linalg.norm(normals, axis=1)[:,None]
    assert np.isfinite(normals).all() and height > .01 and depth > 0
    return pos,normals,np.array(uv,dtype='<f4'),faces


def glb(key, file, family, length):
    image = Image.open(file).convert('RGB')
    pos,normals,uv,faces = solid(image, family, length*.01, key)
    # Embed a GPU-sized copy. The unmodified high-resolution master remains in art.
    image.thumbnail((768,768),Image.Resampling.LANCZOS)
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
            metallicFactor=.04,roughnessFactor=.28 if family=='r' else .58))],
        textures=[dict(source=0)],images=[dict(mimeType='image/jpeg',bufferView=4,name=key)],
        buffers=[dict(byteLength=len(data))],bufferViews=views,accessors=acc)
    header = json.dumps(doc,separators=(',',':')).encode()
    header += b' '*(-len(header)%4)
    packed = struct.pack('<4sIII4s',b'glTF',2,len(header)+len(data)+28,len(header),b'JSON')
    (dest/(key+'.glb')).write_bytes(packed+header+struct.pack('<I4s',len(data),b'BIN\0')+data)
    return np.ptp(pos,axis=0)


def generate():
    lines = []
    missing = []
    for group,names,families,spans,grams in sections:
        listing = art/(group+'.json')
        if (art/'local'/listing.name).exists():
            listing = art/'local'/listing.name
        rows = json.loads(listing.read_text())
        for i, (title,unit,price,origin,_) in enumerate(rows):
            key = f'{group}-{i}'
            file = art/'tat'/(key+'.png')
            if not file.exists():
                file = art/'single'/file.name
            family = families[i]
            if file.exists():
                path = dest/(key+'.glb')
                if not path.exists() or path.stat().st_mtime < max(file.stat().st_mtime,Path(__file__).stat().st_mtime):
                    dims = glb(key,file,family,spans[i])
                    print(key, np.rint(dims*1000).astype(int))
            else:
                missing.append(key)
            unit = unit.replace(' шт.', ' данә').replace(' пара', ' пар').replace('листов','бит').replace('цветов','төс')
            values = [supplies.get(key,key),key,names.split('|')[i],title,unit,origin,price,grams[i],family]
            lines.append('        new('+', '.join(json.dumps(x,ensure_ascii=False) for x in values)+'),')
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
''' + '\n'.join(lines) + '\n    ];\n}\n')
    print(len(lines)-len(missing),'models. Missing:',missing)


if __name__ == '__main__':
    generate()
