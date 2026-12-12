"""Small silverwork fitted to the F07 lobe and nose, Y up, in millimetres."""
import numpy as np


def pieces():
    pos, tri, color = [], [], []

    def tube(line, radius, metal, closed=True):
        base = len(pos)
        for i, point in enumerate(line):
            tangent = line[(i+1) % len(line)] - line[i-1]
            tangent /= np.linalg.norm(tangent)
            u = np.cross(tangent, [0,0,1.])
            u /= np.linalg.norm(u)
            v = np.cross(tangent, u)
            for k in range(6):
                a = np.pi*k/3
                pos.append(point+radius*(u*np.cos(a)+v*np.sin(a)))
                color.append(metal*(.76+.18*np.sin(a)))
                if i or closed:
                    a = base+i*6+k
                    b = base+i*6+(k+1)%6
                    c = base+(i-1)%len(line)*6+k
                    d = base+(i-1)%len(line)*6+(k+1)%6
                    tri.extend(((a,c,d),(a,d,b)))

    def bead(center, radius, metal):
        base = len(pos)
        for i in range(7):
            a = (i-3)*np.pi/6
            for j in range(12):
                az = j*np.pi/6
                pos.append(center+radius*np.array([np.sin(az)*np.cos(a),np.sin(a),np.cos(az)*np.cos(a)]))
                color.append(metal)
                if i:
                    f = base+i*12+j
                    g = base+i*12+(j+1)%12
                    if i!=1: tri.append((f-12,g,f))
                    if i!=6: tri.append((f-12,g-12,g))

    silver = np.array([.78,.76,.70])
    bead(np.array([12.8,1575.9,63.0]), 1.55, silver)
    for side in (-1,1):
        origin = np.array([side*75.,1571.,-37.])
        bead(origin, 2.2, silver)
        t = np.linspace(0, 2*np.pi, 40, endpoint=False)
        def filigree(y, width, length, thickness, tilt=0):
            x = np.sin(t)*width*(1-.38*np.cos(t))
            path = np.column_stack([x, y+length*np.cos(t), 1.2+x*side*.31+tilt*np.sin(2*t)])
            tube(origin+path, thickness, silver)
        filigree(-4, 2.05, 4, .58)
        filigree(-19.5, 6.35, 12.6, .77)
        filigree(-20, 4.1, 9.2, .53, 1)
        filigree(-21, 2.2, 4.4, .55)
        bead(origin+[0,-22.,2.1], 2.3, np.array([.20,.46,.39]))
        bead(origin+[0,-33.,1.4], 1.64, silver)
    return "Silver", np.array(pos)*.001, np.array(tri), np.array(color)
