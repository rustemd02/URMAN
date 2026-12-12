"""Small gold side comb pinned through the swept lock above F07's left ear."""
import numpy as np


def piece(head_xyz):
    """Return one head-bound cloth surface, matching rocket_braid.pieces."""
    vertices, triangles, colors = [], [], []
    gold = np.array([.92, .57, .217])

    def wire(u, v, lift, width, thick, tint):
        # Millimetres in the tangent plane of the hair. U climbs toward
        # the nape, V cuts across the strands. Follow the measured arch
        # of the outer ribbons, allowing loose fibres over the metal.
        u, v, lift, width, thick = np.broadcast_arrays(u, v, lift, width, thick)
        x = 96.95 + .37*u - .006*u*u + .15*v + lift
        y = 1654.3 + .66*u + .75*v - .008*u*u
        z = -49. - .75*u + .66*v
        center = np.stack((x, y, z), axis=1)
        tangent = np.gradient(center, axis=0)
        tangent /= np.linalg.norm(tangent, axis=1, keepdims=True)
        side = np.cross([1., 0., 0.], tangent)
        side /= np.linalg.norm(side, axis=1, keepdims=True)
        out = np.cross(tangent, side)

        angle = np.arange(6)*np.pi/3.
        section = (width[:, None, None]*np.cos(angle)[None, :, None]*side[:, None]
                   + thick[:, None, None]*np.sin(angle)[None, :, None]*out[:, None])
        index = np.arange(len(center)*len(angle)).reshape(len(center), -1) + len(vertices)
        vertices.extend((center[:, None]+section).reshape(-1, 3))
        shade = .86 + .21*np.sin(angle) + .05*np.cos(angle)
        colors.extend(np.tile(shade[:, None]*gold*tint, (len(center), 1)))
        a, b = index[:-1], np.roll(index[:-1], -1, axis=1)
        c, d = index[1:], np.roll(index[1:], -1, axis=1)
        triangles.extend(np.stack([a, b, d, a, d, c], axis=-1).reshape(-1, 3))
        for ring in [index[0, ::-1], index[-1]]:
            triangles.extend((ring[0], left, right) for left, right in zip(ring[1:-1], ring[2:]))

    # Polished spine with one finer arched wire soldered into the ends.
    t = np.linspace(-1, 1, 19)
    taper = 1. - .8*t**10
    wire(17.*t, 0., 1.48, .98*taper, .77*taper, .94)
    wire(16.*t, 4.1*(1.-t*t), 1.55, .54, .57, 1.)

    # A small domed rivet bridges the opening at the centre.
    t = np.linspace(-1., 1., 9)
    dome = np.sqrt(1.02 - t*t)
    wire(1.9*t, 2., 1.66, 2.3*dome, 1.48*dome, 1.)

    # Teeth curve into the hair, tapering to buried rounded points.
    t = np.array([0., .18, .42, .77, 1.])
    taper = np.array([1., .96, .81, .55, .16])
    for u in np.linspace(-14., 14., 8):
        wire(u*(1.+.08*t), -(15.-.18*abs(u))*t, 1.45-6.*t**1.25, .79*taper, .58*taper, .81)

    offset = np.array([0., float(head_xyz[:, 1].max()) - 1.722, 0.])
    return ("Comb", np.asarray(vertices)*.001 + offset,
            np.asarray(triangles, dtype='i'), np.asarray(colors, dtype='f'))
