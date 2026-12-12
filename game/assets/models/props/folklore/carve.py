"""Rebuild the seven static painted carvings. Python 3 + NumPy. Y up, cm."""
import numpy as np
from pathlib import Path
import json, struct
from math import sin, cos, pi
root=Path(__file__).parent
ink='242029'
oak='75422d'
gold='e3ac52'
bone='f3d9a2'
rust='ae4029'
jade='336f68'
hair='382a2a'
faces=[]
def strip(c,rings):
    for a,b in zip(rings,rings[1:]):
        for i in range(len(a)):
            faces.extend([(c,[a[i-1],b[i-1],b[i]]),(c,[a[i-1],b[i],a[i]])])
def shape(c,*rows,n=16):
    rings=[]
    for y,w,d,x,z in rows:
        rings.append([(x+w*cos(i*2*pi/n),y,z+d*sin(i*2*pi/n)) for i in range(n)])
    strip(c,[[np.mean(rings[0],0)]*n]+rings+[[np.mean(rings[-1],0)]*n])
def oval(c,x,y,z,w,h,d):
    shape(c,*[(y-h*cos(t),w*sin(t),d*sin(t),x,z) for t in np.linspace(0,pi,10)])
def line(c,*points):
    p=np.asarray(points,float)
    rings=[]
    u=np.array([0.,0.,1.])
    for i,(x,y,z,r) in enumerate(p):
        t=p[min(i+1,len(p)-1),:3]-p[max(i-1,0),:3]
        t/=np.linalg.norm(t)
        if abs(t@u)>.99: u=np.eye(3)[np.argmin(abs(t))]
        v=np.cross(t,u)
        v/=np.linalg.norm(v)
        u=np.cross(v,t)
        rings.append([[x,y,z]+r*(u*cos(a)+v*sin(a)) for a in np.arange(8)*pi/4])
    strip(c,[[p[0,:3]]*8]+rings+[[p[-1,:3]]*8])
def base(w):
    for c,a,b,r in [(oak,0,.32,1),(gold,.32,.42,.98),(ink,.42,.68,.94)]:
        shape(c,(a,w*r,w*r,0,0),(b,w*r,w*r,0,0),n=32)
def spirit(i):
    base(3)
    coat=[oak,jade,rust,'475054','71334a','654764'][i]
    y=[10,9,6.3,6.9,10.4,8.4][i]
    skin=[oak,bone,'c68449',ink,'ceb591','a59577'][i]
    z=[.75,.3,.5,1,.6,1][i]
    locks=[hair,'163e48',hair,'29262b',rust,ink][i]
    if i==0:
        for s in (-1,1):
            line(oak,(s*1.35,.65,.6,.54),(s*1.1,3,.6,.36),(s*.6,5,-.4,.62))
            oval(hair,s*1.32,.94,.85,.58,.35,.92)
        shape(oak,(4.3,.8,.65,0,-.4),(6,.72,.7,0,-.5),(8.3,1.72,.99,0,0),(9,.6,.6,0,.35))
        line(gold,(0,11,1,.45),(-.27,12,.85,.23),(.22,13,.4,.01))
    else:
        w=[0,2.1,2.2,2.25,2.5,2][i]
        shape(coat,(.65,w,1.8,0,0),(1.2,w*.98,1.64,0,0),(y*.59,1.14,1,0,-.3),(y-1.6,1.72,1.12,0,-.2),(y-.5,.78,.76,0,z*.6))
        for h in [1,1.28]:
            shape(gold,(h,w*.99,1.8,0,0),(h+.1,w*.98,1.76,0,0))
        for j in range(3): oval(gold,0,y-1.7-j*.42,1,.11,.13,.1)
    oval(locks,0,y,z-.43,1.58,1.83,1.39)
    oval(skin,0,y-.12,z+.31,1.27,1.49,1.09)
    for s in (-1,1):
        oval(ink,s*.53,y,z+1.29,.34,.23,.105)
        oval(gold,s*.53,y,z+1.39,.115,.135,.055)
        line(locks,(s*.14,y+.2,z+1.44,.115),(s*.94,y+.42,z+1.08,.14))
        if i==0:
            line(oak,(s*.99,y,z,.42),(s*2.15,y+.84,z-.35,.015))
        if i in (1,3,4,5):
            for j in range(4):
                length=[0,7,0,2.6,8,4][i]
                line(locks,(s*.42,y+1.42,z+.3,.36),(s*(1.12+j*.16),y+.38,z+.85-j*.44,.4),
                     (s*(1.32+j*.29),y-length*.46,z+.68-j*.45,.32),
                     (s*(1.1+j*.43),y-length+j*.23,z+1-j*.6,.035))
        arm=[(2.9,3,1),(2.38,8.6,2),(1,4.35,2),(1.12,4,2),(3.45,7.8,1.6),(1,5,2)][i]
        x,h,d=arm
        if i==1 and s<0: h=4
        line(coat,(s*1.1,y-1.66,0,.65),(s*2.12,y-2.85,.44,.49),(s*x,h,d,.36))
        oval(skin,s*x,h,d,.44,.55,.41)
        if i in (0,4):
            for j in range(4):
                line(skin,(s*(x-.28+.19*j),h,d,.13),(s*(x-.44+.32*j),h-1.1,d+.33,.09),
                     (s*(x-.44+.32*j),h-1.7+abs(j-1)*.2,d+.78,.02))
    line(skin,(0,y+.34,z+1.21,.18),(0,y-.45,z+1.6,.24),(0,y-.59,z+1.47,.05))
    if i in (0,3,2):
        for j in range(-3,4):
            line(locks,(j*.28,y-.78,z+1,.32),(j*.24,y-1.48,z+1.24,.25),(j*.22,y-2.48+abs(j)*.34,z+1.47,.01))
    if i==1:
        line(gold,(1.71,9.12,2,.15),(3.35,9.12,2,.15))
        for j in range(7): line(gold,(1.85+j*.23,9.1,2,.077),(1.85+j*.23,10,2,.05))
    if i==2:
        shape(rust,(7,1.63,1.56,0,.4),(8.4,1.2,1.13,-.41,.2),(8.85,.1,.1,-1.7,.1))
        shape(gold,(7,1.69,1.6,0,.4),(7.22,1.65,1.58,0,.4))
        shape(oak,(3.75,.65,.65,0,2.36),(4.5,1.19,1.19,0,2.36),(4.53,.99,.99,0,2.36),(4.12,.54,.54,0,2.36))
    if i==3:
        for a in np.linspace(-1,1,7):
            line(oak,(.95,3.8,2,.13),(2.62+a,6+a*.5,2,.07))
            oval('758249',2.62+a,6+a*.5,2,.41,.88,.25)
    if i==5:
        line(oak,(-1,.68,2,.14),(-1,6.8,2,.18),(-1.6,7.4,2,.16))
        oval(gold,-1.6,7.4,2,.29,.29,.29)
        shape(ink,(y+.6,1.65,1.53,0,z),(y+1.65,1.21,1,0,z-.2),(y+2.55,.02,.02,.2,z-.6))
        for s in (-1,1): line(bone,(s*.51,y-.63,z+1.33,.115),(s*.43,y-1.17,z+1.44,.01))
def zilant():
    base(4.5)
    line(jade,(4,2,2,.02),(2,1.3,3,.54),(-2,1.5,2,.84),(-3,1.9,-1,1),(0,3,-1,1.68),
         (0,5,0,1.74),(1,7,.6,1.2),(1,9,1,1),(-.6,11,1,1.1))
    for j in range(8):
        oval(gold,[0,.01,.28,.65,.95,1,.95,.56][j],4+j*.79,[.95,1.3,1.43,1.58,1.68,1.76,1.88,1.92][j],1.1-j*.063,.52,.45)
    oval(jade,-.85,11.4,1,1.65,1.33,1.5)
    oval(jade,-2,11,2,1.53,.68,1.02)
    oval(ink,-2,10.6,2,1.42,.22,1)
    for s in (-1,1):
        oval(gold,-1+s*.87,11.72,2.24,.35,.27,.15)
        oval(ink,-1+s*.87,11.72,2.37,.085,.19,.04)
        line(gold,(-1+s*.7,12,1,.46),(s*1.72,13,.4,.25),(s*2.15,14,-.27,.01))
        line(jade,(s*.75,4,-.4,.94),(s*2.43,3,.4,.81),(s*2.8,1,1,.45))
        for j in (-1,0,1):
            line(gold,(s*2.8,1,1,.34),(s*2.8+j*.56,.76,2.6,.02))
        apex=(s*4.8,12,-2)
        edge=[(s*x,y,z) for x,y,z in [(1,5,0),(3.8,4,-1),(5,6,-1.7),(7,5,-2),(7.3,7,-2.4),(9.5,6,-3),(8,10,-3),(9,12.6,-4)]]
        for j,(a,b) in enumerate(zip(edge,edge[1:])):
            faces.append((rust if j%2 else '882c2b',[apex,a,b]))
        for p in edge[1::2]: line(gold,(*apex,.23),(*p,.035))
        line(jade,(s,5,0,.54),(*apex,.38),(s*9,12.6,-4,.04))
    for j in range(5): line(bone,(-3+j*.46,10.92,2.78,.12),(-3+j*.46,10.36,2.78,.01))
    for j in range(5):
        line(gold,(-1.6+j*.4,12.37,1.49,.18),(-1.6+j*.4,13.4+(j%2)*.41,1.49,.05))
def save(name):
    verts=[]
    for c,f in faces:
        a,b,d=np.array(f)
        normal=np.cross(b-a,d-a)
        if np.linalg.norm(normal)<1e-8: continue
        normal/=np.linalg.norm(normal)
        rgb=(np.array(list(bytes.fromhex(c)))/255)**2.2
        verts.extend([(*(.01*p),*normal,*rgb) for p in (a,b,d)])
    v=np.array(verts,dtype='<f4')
    data=v.tobytes()
    acc=[dict(bufferView=0,byteOffset=i*12,componentType=5126,count=len(v),type='VEC3') for i in range(3)]
    acc[0].update(min=v[:,:3].min(0).tolist(),max=v[:,:3].max(0).tolist())
    doc=dict(asset=dict(version='2.0'),scene=0,scenes=[dict(nodes=[0])],nodes=[dict(mesh=0,name=name)],
             meshes=[dict(primitives=[dict(attributes=dict(POSITION=0,NORMAL=1,COLOR_0=2),material=0)])],
             materials=[dict(doubleSided=True,pbrMetallicRoughness=dict(metallicFactor=0,roughnessFactor=.73))],
             accessors=acc,bufferViews=[dict(buffer=0,byteLength=len(data),byteStride=36)],buffers=[dict(byteLength=len(data))])
    j=json.dumps(doc).encode()
    j+=b' '*(-len(j)%4)
    (root/(name+'.glb')).write_bytes(struct.pack('<4sIII4s',b'glTF',2,28+len(j)+len(data),len(j),b'JSON')+j+struct.pack('<I4s',len(data),b'BIN\0')+data)
names=['Shurale','SuAnasy','Bichura','MunchaIyase','Albasty','Ubyr','Zilant']
if __name__=='__main__':
    for i,name in enumerate(names):
        faces.clear()
        if i==6: zilant()
        else: spirit(i)
        save(name)
