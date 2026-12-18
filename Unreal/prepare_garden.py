"""Small Y-up OBJ clusters, UV sections for stems, curved leaves and petals."""
from math import sin, cos, pi
from random import Random
from pathlib import Path
import numpy as np

def tuft(kind, seed):
    rand = Random(seed)
    vertices, faces = [], []
    up = np.array([0., 1., 0.])
    def radial(a):
        return np.array([cos(a), 0., sin(a)])
    def ribbon(path, side, widths, section):
        start = len(vertices) + 1
        for i, (p, width) in enumerate(zip(path, widths)):
            for sign in (-1, 1):
                vertices.append((*(p+sign*width*side), (section+.5+.44*sign)/3, .04+.92*i/(len(path)-1)))
            if i:
                k = start + i*2
                faces.extend(((k-2,k-1,k),(k,k-1,k+1)))
    for i in range({'Grass':78, 'Phlox':9, 'Shrub':25}[kind]):
        a = i*2.39996
        side = radial(a+pi/2)
        out = radial(a)
        start = out*rand.uniform(.01,.31)
        if kind == 'Grass':
            h = rand.uniform(.1,.38)
            ribbon([start,start+up*h*.65+out*.03,start+up*h+out*h*.49],side,[.006,.005,.0004],0)
            continue
        h = rand.uniform(.75,1.42) if kind=='Phlox' else rand.uniform(.4,1.03)
        tip = start+out*rand.uniform(.04,.25)+up*h
        for axis in (side,out):
            ribbon([start,tip],axis,[.008,.003],1)
        for k in range(13):
            p = start+(tip-start)*(.13+.066*k)
            ang = a+k*2.4
            reach = radial(ang)*rand.uniform(.12,.27)
            ribbon([p,p+.36*reach+up*.058,p+.79*reach+up*.065,p+reach+up*.035],
                   radial(ang+pi/2),[.002,.048,.036,.001],0)
        if kind=='Phlox':
            for n in range(11):
                axis = radial(n*2.4)
                center = tip+axis*(.018*n**.5)+up*(.085-.007*n)
                ribbon([tip,center],radial(n*2.4+pi/2),[.003,.002],1)
                for j in range(5):
                    ang = 2*pi*j/5+n
                    ray = radial(ang)*.024
                    ribbon([center, center+ray*.68+up*.008,center+ray+up*.01],
                           radial(ang+pi/2),[.002,.011,.006],2)
    folder=Path(__file__).parent/'Staging'
    folder.mkdir(exist_ok=True)
    with (folder/(kind+'.obj')).open('w') as f:
        f.write('o '+kind+'\n')
        for x,y,z,u,v in vertices:
            f.write(f'v {100*x:.5f} {100*y:.5f} {100*z:.5f}\nvt {u:.5f} {v:.5f}\n')
        for a,b,c in faces:
            f.write(f'f {a}/{a} {b}/{b} {c}/{c}\n')
    print(kind,len(faces),'triangles')

if __name__ == '__main__':
    for i, name in enumerate(('Phlox','Shrub','Grass')):
        tuft(name, 390+i)
