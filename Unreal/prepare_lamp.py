"""Revolved oil reservoir, vent cap, formed tubular guards and wire bail. Centimetres."""
from math import sin, cos, pi
from pathlib import Path
import numpy as np

def lantern():
    verts,faces=[],[]
    def strip(rings):
        base=len(verts)+1
        n=len(rings[0])
        for i,ring in enumerate(rings):
            for j,p in enumerate(ring):
                verts.append(p)
                if i:
                    a=base+(i-1)*n+j
                    b=base+(i-1)*n+(j+1)%n
                    faces.extend([(a,a+n,b),(b,a+n,b+n)])
    def turn(profile):
        strip([[(r*cos(a*pi/20),h,r*sin(a*pi/20)) for a in range(40)] for h,r in profile])
    def tube(path,r):
        rings=[]
        for i,(h,z) in enumerate(path):
            dh,dz=np.subtract(path[min(i+1,len(path)-1)],path[max(i-1,0)])
            length=np.hypot(dh,dz)
            rings.append([(r*cos(a*pi/5),h+r*dz*sin(a*pi/5)/length,z-r*dh*sin(a*pi/5)/length) for a in range(10)])
        strip(rings)
    turn([(0,.1),(0,6.6),(.4,7),(1,7),(1.2,6.5),(3.3,6.3),(4.5,5),(5,3),(5.4,3.8),(6,3.8),(6,1),(7,1)])
    turn([(17,.2),(17,4.6),(17.4,5.1),(18,5.1),(18.3,4),(20,3.4),(21,3.3),(21.2,4.2),(21.7,4.2),(22.6,2.4),(23,1),(23,.2)])
    for side in (-1,1):
        tube([(h,side*z) for h,z in [(3,5),(4,6.2),(6,7.3),(13,7.5),(17,7.1),(19,6),(20,3.1)]],.78)
    tube([(16,-7.3)]+[(23+8*sin(i*pi/24),-8*cos(i*pi/24)) for i in range(25)]+[(16,7.3)],.19)
    for h,r in [(8,5.1),(14,4.6)]:
        turn([(h+.14*sin(i*pi/4),r+.14*cos(i*pi/4)) for i in range(9)])
    with (Path(__file__).parent/'Staging/Lantern.obj').open('w') as f:
        f.write('o Lantern\n')
        for x,y,z in verts:
            f.write(f'v {x:.5f} {y:.5f} {z:.5f}\nvt {x*.03+.5:.5f} {y*.03:.5f}\n')
        for a,b,c in faces:f.write(f'f {a}/{a} {b}/{b} {c}/{c}\n')
if __name__=='__main__':lantern()
