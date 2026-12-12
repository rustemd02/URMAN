"""Fit Rocketbox's four 30 Hz captures to the village's five motion states.

Work before renaming Bip01 bones. The imported Walk is in place, Y up, +Z
forward. All joint offsets here are local and use glTF xyzw quaternions.
"""
import numpy as np


_ROOT = ("Bip01", "translation")
_GROUND_SPEED = 1.4  # AuthoredWorldDirector.Schedules, before cadence scaling
# Offset only the resting state. Keep speech and heel contact on their cues.
_IDLE_PHASE = {
    "Kid1": .48, "Kid2": .21, "Kid3": .13, "Mansur": .29, "Gulsina": .61,
    "TimurHazrat": .72, "Naila": .42, "Tamara": .85, "Rinat": .57, "PhoneGuy": .31,
}


def _unit(values):
    return values / np.linalg.norm(values, axis=-1, keepdims=True)


def _blend(a, b, weight, rotation=True):
    if not rotation:
        return a + weight * (b - a)
    # Stay on the same quaternion hemisphere across the overlap.
    b = np.where(np.sum(a * b, axis=-1, keepdims=True) < 0, -b, b)
    return _unit(a + weight * (b - a))


def _turn(tracks, bone, axis, degrees):
    """Postmultiply the capture with a local-axis correction."""
    key = ("Bip01 " + bone, "rotation")
    if key not in tracks:
        return
    q = tracks[key]
    h = np.deg2rad(degrees) * .5
    xyz = np.zeros_like(q[:, :3])
    xyz[:, axis] = np.sin(h)
    turn = np.column_stack((xyz * q[:, 3:4] + np.cross(q[:, :3], xyz),
                            -np.sum(q[:, :3] * xyz, axis=1)))
    tracks[key] = q * np.cos(h).reshape(-1, 1) + turn


def _loop(clip, begin, end, fade=.6):
    # Overlap two measured portions of the take. Both the motion and its
    # velocity continue through the seam, without a pause at the last key.
    seconds, source = clip
    fps = (len(source[_ROOT]) - 1) / seconds
    first, last = round(begin * fps), round(min(seconds, end) * fps)
    overlap = min((last - first) // 3, round(fade * fps))
    t = np.linspace(0, 1, overlap + 1)[:, None]
    weight = t * t * (3 - 2 * t)
    tracks = {}
    for key, values in source.items():
        section = values[first:last + 1]
        result = section[overlap:].copy()
        result[-overlap - 1:] = _blend(section[-overlap - 1:], section[:overlap + 1],
                                       weight, key[1] == "rotation")
        tracks[key] = result
    return (last - first - overlap) / fps, tracks


def _cycle(clip, female, role):
    # A gait is already a full cycle. Preserve the stance interval instead
    # of overlapping steps. Resolve the small capture mismatch locally at
    # the cut, then start with the left heel as expected by Alsu's foot IK.
    _, source = clip
    count = len(source[_ROOT]) - 1
    start = round(count * (10 if female else 26) / 36)
    tracks = {}
    for key, values in source.items():
        rotation = key[1] == "rotation"
        merged = _blend(values[0], values[-1], .5, rotation)
        data = np.roll(values[:-1], -start, axis=0)
        data[-start] = merged
        tracks[key] = np.vstack((data, data[0]))

    phase = np.linspace(0, np.pi * 2, count + 1)
    # Distance of one left-to-left step pair measured in the contact phase.
    # The children already have shorter leg chains. Account also for their
    # authored height variation, preserving the captured knee and toe roll.
    stride = 1.46 if female else 1.24
    if role.startswith("Kid"):
        stride *= (.82 if female else .79) * {"Kid1": .92, "Kid2": .96, "Kid3": 1.02}[role]
        # Relax the arm swing with a little more elbow flex and room for
        # the schoolbag straps. The head counters the shoulder roll.
        for side, sign in (("L", 1), ("R", -1)):
            _turn(tracks, side + " UpperArm", 1, -sign * 2.8)
            _turn(tracks, side + " Forearm", 2, -8 + sign * 3 * np.cos(phase - .3))
        _turn(tracks, "Spine2", 1, 1.5 * np.sin(phase))
        _turn(tracks, "Head", 1, -1.1 * np.sin(phase - .22))
    elif role in ("Mansur", "Gulsina", "Tamara", "TimurHazrat"):
        for side in ("L", "R"):
            key = ("Bip01 " + side + " UpperArm", "rotation")
            q = tracks[key]
            tracks[key] = _blend(_unit(np.mean(q[:-1], axis=0)), q, .79)
    return stride / _GROUND_SPEED, tracks


def adapt(role, clips):
    """Return fresh (duration, sampled tracks) pairs. Never edit shared takes."""
    source = {}
    for name in ("Idle", "Walk", "Talk", "Sit"):
        seconds, incoming = clips[name]
        tracks = {}
        for key, values in incoming.items():
            array = np.asarray(values, dtype=float)
            if key[1] == "rotation":
                signs = np.sum(array[:-1] * array[1:], axis=1) < 0
                array = _unit(array) * np.cumprod(np.where(np.r_[False, signs], -1, 1))[:, None]
            tracks[key] = array
        source[name] = float(seconds), tracks

    # f_idle_neutral_01 is 15.53 s, m_idle_neutral_01 is 11.67 s. The two
    # performers gesture and land their feet at different times.
    female = source["Idle"][0] > 13
    child = role.startswith("Kid")
    if female:
        talk = (10.4, 16.9) if role in ("Gulsina", "Tamara", "Kid2") else (4.1, 11.3)
    else:
        talk = (10.5, 17.4) if role in ("Mansur", "TimurHazrat", "Kid1") else (4.9, 11.4)
    # The late part of Sit reaches out and changes leaning position. Select
    # the hands-in-lap section, leaving enough time for a look and a breath.
    motions = {
        "Idle": _loop(source["Idle"], 0, 8.6 if female else 7.8, .95),
        "Walk": _cycle(source["Walk"], female, role),
        "Talk": _loop(source["Talk"], *talk),
        "Tension": _loop(source["Idle"], 0, 3.9),
        "Bench": _loop(source["Sit"], 0, 5.3),
    }

    for name, (_, tracks) in motions.items():
        if name == "Walk":
            continue
        # Restrict the large scouting turns to a glance near the listener.
        if name != "Talk":
            for joint in ("Neck", "Head", "Spine", "Spine1", "Spine2"):
                key = ("Bip01 " + joint, "rotation")
                if key in tracks:
                    q = tracks[key]
                    amount = .18 if name == "Tension" else .78
                    if name == "Idle" and female:
                        amount = .28 if role in ("Alsu", "Gulsina") else .39
                    tracks[key] = _blend(q[0], q, amount)
        if name == "Bench":
            # 460 mm slats, tilted back rest. The men's seated capture
            # rests lower than the women's; preserve both hand contacts.
            tracks[_ROOT][:, 1] += .016 if female else .033
            tracks[_ROOT][:, 2] += .084
            if role == "Gulsina":
                # Rest the wrists on the wool rather than inside the folds.
                _turn(tracks, "L Forearm", 2, -8.8)
                _turn(tracks, "R Forearm", 2, -5.2)
            elif role == "Mansur":
                _turn(tracks, "R Forearm", 2, -3.2)
            continue

        if name == "Tension":
            t = np.linspace(0, 2 * np.pi, len(tracks[_ROOT]))
            _turn(tracks, "Spine1", 2, 2.2 + .35 * np.sin(t))
            _turn(tracks, "Head", 2, -4.1 + .65 * np.sin(t - .5))
            for side in ("L", "R"):
                _turn(tracks, side + " Forearm", 2, -8)
        if child:
            for side, sign in (("L", 1), ("R", -1)):
                _turn(tracks, side + " UpperArm", 1, -sign * 2.5)
                _turn(tracks, side + " Forearm", 2, -4)
            _turn(tracks, "Head", 2, -3 if role == "Kid3" else -5)
        if name == "Idle" and role in _IDLE_PHASE:
            start = round(_IDLE_PHASE[role] * (len(tracks[_ROOT]) - 1))
            for key, values in tracks.items():
                tracks[key] = np.concatenate((values[start:-1], values[:start + 1]))
    return motions
