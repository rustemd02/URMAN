"""Alsu's upper-body acting over the shared F07/F08 capture.

Run on the uncompressed Bip01 tracks. The floor contacts, lower body and
clip clocks stay with rocket_motion and the in-game walk controller.
"""
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.ndimage import gaussian_filter1d

from rocket_motion import _blend, _turn, _unit


def _soften(q, sigma):
    # The duplicate last sample must not get a second vote at the seam.
    # Input quaternions in the capture are already hemisphere-continuous.
    smooth = _unit(gaussian_filter1d(q[:-1], sigma, axis=0, mode="wrap"))
    return np.vstack((smooth, smooth[0]))


def _curve(t, keys):
    # Monotone cubic segments leave level holds between acting beats.
    times, values = np.asarray(keys).T
    return PchipInterpolator(times, values)(t)


def refine(motions):
    """Shape the five loops in place for both costumes."""
    idle = motions["Idle"][1]
    talk = motions["Talk"][1]
    # Relaxed hand from the pause following the last gesture. The source
    # otherwise alternates a pointing finger with a clenched fist.
    fingers = {key: values[round(.77*(len(values)-1))].copy()
               for key, values in talk.items() if " Finger" in key[0]}
    for action, (_, tracks) in motions.items():
        count = len(tracks["Bip01", "translation"])
        t = np.linspace(0, 1, count)
        walking = action == "Walk"
        for key, q in tuple(tracks.items()):
            joint, prop = key
            if prop != "rotation" or not joint.endswith(
                    (" Neck", " Head", " Clavicle", " UpperArm", " Forearm", " Hand")):
                continue
            tracks[key] = _soften(q, .85 if walking else 2.8 if action == "Talk" else 1.8)

        if action == "Bench":
            # Ease the extension of the wrist over the knee.
            _turn(tracks, "R Hand", 2, 8)
            _turn(tracks, "L Hand", 2, 4)
            continue

        if action == "Talk":
            # An open left hand leads, then settles while the right answers.
            # The original both-hands drop falls on the end of the second
            # phrase. Lower the arms gradually before the sharp release.
            left = _curve(t, [(0, .08), (.06, .08), (.22, .83), (.32, .82),
                              (.44, .41), (.54, .38), (.67, .12), (.8, .08), (1, .08)])
            right = _curve(t, [(0, .1), (.12, .1), (.24, .38), (.34, .57),
                               (.49, .72), (.57, .72), (.69, .21), (.8, .1), (1, .1)])
            for key, q in tuple(tracks.items()):
                joint = key[0]
                if key in fingers:
                    tracks[key] = _blend(fingers[key], _soften(q, 2.6), .25)
                elif joint.endswith((" UpperArm", " Forearm", " Hand", " Clavicle")):
                    weight = left if " L " in joint else right
                    if joint.endswith(" Hand"):
                        weight = weight * .81
                    tracks[key] = _blend(idle[key][0], q, weight[:, None])
            # Acknowledging nod, followed by a pause. Reduce the abrupt
            # sideways tilt while she brings her right hand up.
            _turn(tracks, "Head", 1, _curve(t, [(0, 0), (.35, 0), (.55, -4.4),
                                               (.66, -3.2), (.8, 0), (1, 0)]))
            _turn(tracks, "Head", 2, _curve(t, [(0, 0), (.08, 0), (.15, 2.1),
                                               (.21, -.6), (.32, 0), (.65, 0),
                                               (.77, 1.5), (.89, 0), (1, 0)]))
        elif action == "Idle":
            _turn(tracks, "Head", 1, _curve(t, [(0, .2), (.12, .2), (.35, 2.1),
                                               (.51, 2.1), (.83, .2), (1, .2)]))
            # A brief listening tilt as the hands return to rest.
            _turn(tracks, "Head", 2, _curve(t, [(0, 0), (.039, -1.35), (.082, -1.6),
                                                (.168, 0), (1, 0)]))
            _turn(tracks, "R Forearm", 2, _curve(t, [(0, -2), (.24, -2), (.47, -5.3),
                                                    (.64, -4), (.88, -2), (1, -2)]))
        elif action == "Tension":
            _turn(tracks, "Head", 0, -1.7)
            _turn(tracks, "Head", 1, .9)

        for side, sign in (("L", 1), ("R", -1)):
            # Hand clearance on the belted jacket and the narrow summer top.
            _turn(tracks, side + " UpperArm", 1, -sign * (1.3 if walking else 1.45))
        for key, relaxed in fingers.items():
            if walking:
                # The walk take has no finger keys. Ease out of the dialogue
                # pose without snapping the digits to a straight bind pose.
                tracks[key] = np.tile(relaxed, (count, 1))
            elif action != "Talk" and key in tracks:
                tracks[key] = _blend(relaxed, tracks[key], .52)
    return motions
