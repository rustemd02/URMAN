"""Small silverwork fitted to the F07 earlobes, Y up, in millimetres."""
import numpy as np
from scipy.spatial.transform import Rotation


def swing(points, normals):
    """Four small rotations around the bail. Leave the ear wire fixed."""
    pivot = np.column_stack((.073*np.sign(points[:,0]), np.full(len(points),1.5632),
                             np.full(len(points),-.037)))
    # Each side starts with the 20 six-sided rings of the wire. Selecting
    # whole parts keeps the connector bead rigid as it turns in the loop.
    free = np.ones(len(points), dtype=bool)
    free.reshape(2,-1)[:,:20*6] = False
    for name, axis in (("Right",[0,0,1]), ("Left",[0,0,-1]),
                       ("Front",[-1,0,0]), ("Back",[1,0,0])):
        turn = Rotation.from_rotvec(.24*np.array(axis))
        arm = points - pivot
        yield name, (turn.apply(arm)-arm)*free[:,None], (turn.apply(normals)-normals)*free[:,None]


def pieces():
    pos, tri, color = [], [], []

    def connect(first, second):
        for a, b, c, d in zip(first, np.roll(first,-1), second, np.roll(second,-1)):
            tri.extend(((a, b, d), (a, d, c)))

    def ring(points, metal, previous=None):
        indices = np.arange(len(points)) + len(pos)
        pos.extend(points)
        color.extend(np.broadcast_to(metal, points.shape))
        if previous is not None:
            connect(previous, indices)
        return indices

    def wire(path, axis, radius, metal):
        # The second section direction stays perpendicular to the hoop.
        # This also handles the near-vertical plane through the lobe.
        angles = np.arange(6)*np.pi/3
        start = last = None
        for i, point in enumerate(path):
            tangent = path[(i+1) % len(path)] - path[i-1]
            outward = np.cross(tangent, axis)
            outward /= np.linalg.norm(outward)
            section = np.outer(np.cos(angles), outward) - np.outer(np.sin(angles), axis)
            last = ring(point + radius*section, metal, last)
            if i == 0:
                start = last
        connect(last, start)

    def bead(center, scale, metal, n=8):
        az = np.arange(n)*2*np.pi/n
        circle = np.column_stack((np.sin(az), np.zeros(n), np.cos(az)))
        last = None
        for y in (-.72, 0., .72):
            last = ring(center + scale*(circle*np.sqrt(1-y*y) + [0,y,0]), metal, last)
            if y < 0:
                first = last
        for poles, sign in ((first[::-1], -1), (last, 1)):
            k = len(pos)
            pos.append(center + scale*np.array([0.,sign,0.]))
            color.append(metal)
            tri.extend((a, b, k) for a, b in zip(poles, np.roll(poles,-1)))

    bright = np.array([.92,.86,.75])
    silver = np.array([.52,.48,.43])
    oxide = np.array([.078,.064,.055])
    up = np.array([0.,1.,0.])
    for side in (-1, 1):
        # The wire enters the F07 lobe above its lowest edge, emerges
        # on its outer face and passes through the small suspended bail.
        origin = np.array([side*73.,1570.,-37.])
        axis = np.array([side*.8,0.,.6])
        t = np.arange(20)*np.pi/10
        wire(origin + np.outer(4.2*np.sin(t),axis) + np.outer(6.3*np.cos(t),up),
             np.cross(axis,up), .42, bright)
        bead(origin + [0,-6.8,0], 1.45, silver)
        bead(origin + [0,-7.95,0], np.array([1.54,.48,1.54]), bright)
        bead(origin + [0,-9.02,0], 1.10, silver)

        # A shallow blackened drop under a single burnished edge. The
        # two pendants sit at slightly different angles to the cheeks.
        a = side*.37 + .065
        across = np.array([np.cos(a),0.,-np.sin(a)])
        out = np.cross(across,up)
        center = origin + [0,-16.3,0]
        t = np.arange(28)*np.pi/14
        rim = np.outer(3.12*np.sin(t)*(1-.56*np.cos(t)),across) + np.outer(6.54*np.cos(t),up)
        wire(center + rim, -out, .46, bright)
        front = ring(center + rim + .22*out, oxide)
        back = ring(center + rim - .22*out, silver, front)
        for edge, sign in ((front[::-1], 1), (back, -1)):
            k = len(pos)
            pos.append(center + .46*sign*out)
            color.append(oxide if sign > 0 else silver)
            tri.extend((b,c,k) for b,c in zip(edge,np.roll(edge,-1)))

        # Raised grainwork around the stone catches moving highlights.
        setting = center - 2.98*up + .58*out
        for angle in np.arange(8)*np.pi/4:
            radial = np.sin(angle)*across + np.cos(angle)*up
            bead(setting + 1.97*radial, .70, bright, 6)
        for y in (.22, 1.86, 3.38):
            bead(center + y*up + .44*out, .62, silver, 6)
        bead(setting, 1.45, silver)
        bead(setting + .88*out, 1.07, np.array([.16,.41,.38]))
        bead(center - 7.47*up, 1.06, bright)
    return "Silver", np.array(pos)*.001, np.array(tri), np.array(color)
