"""In-place motion for the nine URMAN rigs, in the glTF frame (+Y up, +Z front).

Keep the original skeletons, channel targets and hand articulation. Compute
ankle targets in metres before solving the two leg segments of each actor.
The movement owner advances the actor, never the animation's root.
"""
import copy
import math
import numpy as np


# Boot sole Y on the source display board (shared with the low shoes), stance
# half-width, lateral elbow clearance, breathing phase and lead hand.
_FIT = {
    'Mansur':      (-.04199, .124, .262,  .4, -1),
    'Gulsina':     (-.05073, .110, .244, 1.7,  1),
    'Tamara':      (-.05668, .119, .263, 3.2, -1),
    'PhoneGuy':    (-.04168, .119, .251, 5.4,  1),
    'TimurHazrat': (-.04182, .115, .257, 2.7, -1),
    'Alsu':        (-.04194, .102, .217, 4.3,  1),
    'Rinat':       (-.04165, .120, .258, 2.1,  1),
    'Resident':    (-.04413, .118, .249,  .9, -1),
    'Naila':       (-.04406, .105, .211, 3.7, -1),
}


def _rx(degrees):
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    return np.array([[1., 0, 0], [0, c, -s], [0, s, c]])


def _ry(degrees):
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, 0, s], [0, 1., 0], [-s, 0, c]])


def _rz(degrees):
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1.]])


def _unit(v):
    return v / np.linalg.norm(v)


def _aim(basis, direction):
    # Shortest arc, preserving the roll of the bind pose.
    a, b = _unit(basis[:, 1]), _unit(direction)
    x, y, z = np.cross(a, b)
    k = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return (np.eye(3) + k + k @ k / (1 + a @ b)) @ basis


def _quat(m):
    # Largest-component branch keeps near-180 degree thigh rotations stable.
    a, b, c = np.diag(m)
    i = np.argmax([a, b, c, a + b + c])
    if i == 3:
        return _unit(np.array([m[2,1]-m[1,2], m[0,2]-m[2,0], m[1,0]-m[0,1], 1+a+b+c]))
    j, k = (i + 1) % 3, (i + 2) % 3
    q = np.empty(4)
    q[i] = 1 + m[i,i] - m[j,j] - m[k,k]
    q[j], q[k], q[3] = m[i,j]+m[j,i], m[i,k]+m[k,i], m[k,j]-m[j,k]
    return _unit(q)


def _ease(x):
    x = min(1., max(0., x))
    return x * x * (3 - 2*x)


def _foot(phase, stride, ankle_height):
    # Heel contact, flat support, toe roll, then unloaded recovery. During
    # support the contact point moves back exactly one metre per metre walked.
    u = (phase - .57) / .43
    advance = stride * (.225 - phase + _ease(u))
    pitch = (-8 * (1 - _ease(phase / .095))
             + 22 * _ease((phase - .39) / .20)
             - 30 * _ease((phase - .63) / .30))
    roll = _rx(pitch)
    pivot = np.array([0., -ankle_height, .19 if pitch > 0 else -.054])
    lift = .062 * math.sin(math.pi * max(0., u)) ** 2
    return pivot - roll @ pivot + [0, lift, advance], roll


def _pose(who, action, t, duration, p, rest, floor):
    sole, stance, elbow_x, phase, lead = _FIT[who]
    walking, talking, alert = action == 'Walk', action == 'Talk', action == 'Tension'
    older = who in ('Mansur', 'Gulsina', 'Tamara')
    seated = action == 'Bench'
    cycle = math.tau * t
    breath = math.sin(cycle + phase)
    reach = (.5 - .5 * math.cos(cycle)) ** 2 if talking else 0.
    pulse = (.5 - .5 * math.cos(2 * cycle)) * reach
    sway = math.sin(cycle) if walking else breath * .25
    yaw = -5.8 * math.cos(cycle) if walking else lead * (4.8 + 1.65 * breath)
    roll = 1.65 * sway if walking else lead * (1.9 + .55 * breath)
    if not walking and not seated:
        # Settle on the supporting foot. The shoulder girdle turns back
        # towards the listener when the hand comes up during speech.
        roll += lead * (.82 if older else 1.22) * (1.-.7*reach)
        yaw += lead * 2.8 * (1.-reach)
    if seated:
        yaw = roll = 0.
    pelvis = _ry(yaw) @ _rz(roll)
    root = p[1].copy()
    root[0] += .018 * sway + (0 if walking else lead * .014)
    if not walking and not seated:
        root[0] += lead * (.007 if older else .013) * (1.-.66*reach)
    root[1] += floor - sole
    if seated:
        # Local origin is the centre of the board. Leave 19 cm between
        # the pelvis and the back rail. Keep the pelvis still while breathing.
        root[:] = (0., floor + (.594 if who == 'Gulsina' else .583), .092)
    targets = []
    for side, thigh in [(1, 55), (-1, 60)]:
        ankle = thigh + 2
        goal = p[ankle].copy()
        goal[1] += floor - sole
        goal[0] = side * (.087 if walking else stance)
        toe = _ry(side * (3 if walking else 7))
        if seated:
            goal[0] = side * (.113 if who == 'Gulsina' else .146)
            goal[2] = .514 + side*.026
        elif walking:
            q = (t + (0 if side == 1 else .5)) % 1
            delta, tilt = _foot(q, 1.4 * duration, p[ankle,1] - sole)
            goal += delta
            toe = tilt @ toe
        else:
            goal[2] += side * lead * .066
        hip_offset = pelvis @ (p[thigh] - p[1])
        a = np.linalg.norm(p[thigh+1] - p[thigh])
        b = np.linalg.norm(p[ankle] - p[thigh+1])
        dx, _, dz = goal - root - hip_offset
        max_y = goal[1] - hip_offset[1] + math.sqrt((a+b-.0013)**2 - dx*dx - dz*dz)
        targets.append((thigh, goal, toe, hip_offset, a, b, max_y))

    # Lower at double support and rise over the loaded foot. Respect the
    # shorter leg's available reach even on the smallest rig.
    if not seated:
        root[1] -= (.025 + .020 * math.cos(2 * cycle - .44)) if walking else (.0025 + .003 * alert)
    root[1] = min(root[1], *(v[-1] for v in targets))
    world = {0: rest[0], 1: pelvis @ rest[1]}
    for thigh, goal, toe, hip_offset, a, b, _ in targets:
        hip = root + hip_offset
        direction = _unit(goal - hip)
        length = np.linalg.norm(goal - hip)
        along = (a*a - b*b + length*length) / (2*length)
        forward = toe[:, 2]
        pole = _unit(forward - direction * (direction @ forward))
        knee = hip + direction * along + pole * math.sqrt(max(0., a*a - along*along))
        world[thigh] = _aim(rest[thigh], knee - hip)
        world[thigh+1] = _aim(rest[thigh+1], goal - knee)
        world[thigh+2] = toe @ rest[thigh+2]

    twist = -.77 * yaw if walking else -2.7 * lead + 2.5 * lead * reach + 1.55 * breath
    lean = (3.8 if seated else 2.6 if older else 1.6) + .52 * breath + 1.6 * walking + 2.1 * alert
    chest = _ry(twist) @ _rx(lean) @ _rz(-.66 * roll)
    world[2] = _ry(yaw * .45) @ _rx(lean * .46) @ rest[2]
    world[3] = _rx(lean * .79) @ rest[3]
    world[4] = chest @ rest[4]
    glance = (.66 if walking else 3.25) * math.sin(cycle + phase + .34)
    nod = 1.7 + .95 * breath + 3.8 * pulse - 1.8 * alert
    world[5] = _ry(glance * .4) @ _rx(lean + nod * .4) @ rest[5]
    world[6] = _ry(glance) @ _rx(lean * .44 + nod) @ _rz(lead * (reach - 1.85)) @ rest[6]

    for side, shoulder in [(1, 7), (-1, 31)]:
        upper = shoulder + 1
        gesture = (1 if side == lead else .18) * reach
        swing = -side * math.cos(cycle - .18) if walking else 0.
        resting = 0 if walking else (1 if side == lead else 0)
        upper_angle = -6.5 + 14 * swing + 10 * gesture + breath
        lower_angle = 12 + 17 * swing + 46 * gesture + 7 * alert + (6+2*breath) * resting
        lateral = elbow_x - abs(p[upper, 0]) - .008 + .013 * gesture
        if not walking and not seated:
            upper_angle += 4.3*resting - 1.8*side*lead*breath
            lower_angle += 5.3*resting + 2.1*side*lead*breath
            lateral += .005*side*lead
        if seated:
            lateral = .272 - abs(p[upper, 0])
        length = np.linalg.norm(p[upper+1] - p[upper])
        spread = math.degrees(math.asin(min(.58, lateral / length)))
        if seated:
            # Elbows just outside the jacket, wrists over the thighs.
            world[shoulder] = chest @ _rz(-side*8) @ rest[shoulder]
            world[upper] = _rx(-9 if who == 'Gulsina' else -16) @ _rz(-side*(90-spread)) @ rest[upper]
            angle = (67 if who == 'Gulsina' else 53) - side*1.5
            forearm = _ry(-side*23) @ _rx(-angle) @ _rz(-side*93)
            world[upper+1] = forearm @ rest[upper+1]
            world[upper+2] = _rx(angle-84) @ forearm @ _rx(62) @ rest[upper+2]
            continue
        # The bind arms extend horizontally. Drop them with the palm facing
        # inwards; bend at the elbow and allow the wrist to follow with lag.
        world[shoulder] = chest @ _rz(-side * (5.5 + 1.4 * resting)) @ rest[shoulder]
        world[upper] = chest @ _rx(-upper_angle) @ _rz(-side * (90 - spread)) @ rest[upper]
        # Leave room for the coat hem at rest. Turning the palm toward
        # the pocket must not pull the fingers through the hip.
        cuff_angle = 87 - 2*alert if who in ('Gulsina','Tamara','Alsu','Naila') else 88
        forearm = _ry(-side * (gesture * 14 + resting * 6)) @ _rx(-lower_angle) @ _rz(-side * cuff_angle)
        world[upper+1] = chest @ forearm @ rest[upper+1]
        hand = _rx(5 + 2.2 * math.sin(cycle - .8) - pulse * 8) @ forearm
        world[upper+2] = chest @ hand @ rest[upper+2]
    return rest[0].T @ root, world


def animate(d, arr, put):
    """Replace the motion samples without changing kit names or the skin."""
    nodes = d['nodes']
    animations = {a['name']: a for a in d['animations']}
    for skin in d['skins']:
        who = skin['name'].removesuffix('_Rig')
        joints = skin['joints']
        indices = {n: i for i, n in enumerate(joints)}
        parent = {indices[c]: i for i, n in enumerate(joints)
                  for c in nodes[n].get('children', []) if c in indices}
        floor = next(n['translation'][1] for n in nodes if n['name'] == who + '_Anchor')
        inv = arr(skin['inverseBindMatrices']).astype(float).reshape(-1,4,4).transpose(0,2,1)
        bind = np.linalg.inv(inv)
        p = bind[:, :3, 3].copy() - bind[0, :3, 3]
        rest = bind[:, :3, :3]
        fingers = {}
        idle = animations[who + '_Idle']
        for ch in idle['channels']:
            i = indices[ch['target']['node']]
            if ch['target']['path'] != 'rotation' or not (11 <= i <= 30 or 35 <= i <= 54):
                continue
            q = arr(idle['samplers'][ch['sampler']]['output'])[0].astype(float)
            base = np.array(nodes[joints[i]].get('rotation', [0., 0., 0., 1.]))
            if base @ q < 0:
                q = -q
            fingers[i] = _unit(.29 * base + .71 * q)
        actions = ['Idle', 'Talk', 'Tension', 'Walk']
        if who in ('Gulsina', 'Mansur'):
            bench = copy.deepcopy(idle)
            bench['name'] = who + '_Bench'
            d['animations'].append(bench)
            animations[bench['name']] = bench
            actions.append('Bench')
        for action in actions:
            animation = animations[who + '_' + action]
            duration = {'Idle': 3.62, 'Talk': 3.18, 'Tension': 2.68, 'Bench': 4.68,
                        'Walk': .75 if who == 'Alsu' else .94}[action]
            steps = 40 if action == 'Walk' else 48
            times = np.linspace(0, duration, steps+1, dtype='f')
            def clock(t):
                index = put(t)
                d['accessors'][index].update(min=[0.], max=[float(t[-1])])
                return index
            full, still = clock(times), clock(times[[0, -1]])
            frames = [_pose(who, action, k/steps, duration, p, rest, floor) for k in range(steps)]
            frames.append(frames[0])
            for ch in animation['channels']:
                sampler = animation['samplers'][ch['sampler']]
                i = indices[ch['target']['node']]
                path = ch['target']['path']
                if path == 'translation' and i == 1:
                    keys = np.array([v[0] for v in frames])
                elif path == 'rotation' and i != 0 and i in frames[0][1]:
                    keys = np.array([_quat(rot[parent[i]].T @ rot[i]) for _, rot in frames])
                    for j in range(1, len(keys)):
                        if keys[j-1] @ keys[j] < 0:
                            keys[j] *= -1
                else:
                    base = arr(sampler['output'])[0]
                    # Preserve the hand and finger animation and the bind skeleton.
                    # Both arm segments of Tamara's source were exceptionally long.
                    if action != 'Bench' and path == 'translation' and i in (9,10,33,34):
                        base = base * {'Tamara':.819, 'Alsu':1.054, 'Mansur':1.052,
                                       'TimurHazrat':1.053}.get(who,1.)
                    if path == 'rotation' and i in fingers:
                        base = fingers[i]
                    keys = np.array([base, base])
                sampler.update(input=still if len(keys) == 2 else full,
                               interpolation='LINEAR', output=put(keys.astype('f')))
