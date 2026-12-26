"""Render original URMAN sounds from oscillators, resonances and filtered noise.

Run with Python 3, numpy and scipy. No network, external samples, speech or
runtime synthesis. Times in seconds, pitches in Hz. 24 kHz PCM16.
"""
from pathlib import Path
import wave

import numpy as np
from scipy import signal

OUT = Path(__file__).resolve().parents[1] / "game/assets/audio/act1/foley"
RATE = 24000
TAU = np.pi * 2


def time(seconds):
    return np.arange(round(seconds * RATE)) / RATE


def add(track, at, part):
    i = round(at * RATE)
    n = min(len(track) - i, len(part))
    if n > 0:
        track[i:i+n] += part[:n]


def band(rng, n, low, high):
    sos = signal.butter(2, (low, high), btype="bandpass", fs=RATE, output="sos")
    noise = signal.sosfilt(sos, rng.normal(size=n+1024))[1024:]
    return noise / noise.std()


def decay(t, attack, tail):
    return (1 - np.exp(-t / attack)) * np.exp(-t / tail)


def save(name, samples, rms=.086, loop=False, directory=OUT):
    if not loop:
        n = min(len(samples)//5, 720)
        samples[-n:] *= np.cos(np.linspace(0, TAU/4, n)) ** 2
    samples *= min(rms / np.sqrt(np.mean(samples**2)), .70 / np.abs(samples).max())
    directory.mkdir(parents=True, exist_ok=True)
    with wave.open(str(directory / (name + ".wav")), "wb") as stream:
        stream.setparams((1 if samples.ndim == 1 else 2, 2, RATE, 0, "NONE", ""))
        stream.writeframes(np.rint(samples * 32767).astype("<i2").tobytes())


def contact(rng, base, tail, brightness=1):
    """Impact, short irregular plate resonances and the sound of the striker."""
    t = time(tail * 8)
    sound = np.zeros_like(t)
    for ratio, level in zip((1, 1.63, 2.71, 4.84, 6.6, 8.53), (1, .61, .44, .26, .13, .08)):
        hz = base * ratio * rng.uniform(.98, 1.02)
        sound += level * np.sin(TAU * hz * t) * decay(t, .0006, tail/ratio**.45)
    return sound + brightness * band(rng, len(t), 540, 5600) * decay(t, .0002, .006)


def surface(rng, duration, low, high, grain):
    """A bowed friction envelope broken up by many small stick-slip events."""
    t = time(duration)
    envelope = np.sin(np.pi * t / duration)**1.4
    pulses = np.zeros_like(t)
    for at in rng.uniform(0, duration, round(grain * duration)):
        add(pulses, at, rng.uniform(.3, 1.4) * decay(time(.024), .0006, rng.uniform(.001, .005)))
    return envelope * (.12 + pulses) * (band(rng, len(t), low, high)
                                       + .4 * band(rng, len(t), low * .3, low))


def niva():
    """Dry close sounds. The vehicle itself supplies position and attenuation."""
    rng = np.random.default_rng(311766)
    # First the rubber seal, then the latch and a small pane rattle. The
    # lighter lid has no glass and rings at a higher frequency than the door.
    for name, base, tail in (("niva_door", 86, .062), ("niva_lid", 134, .045)):
        t = time(.45)
        out = .36 * band(rng, len(t), 63, 330) * decay(t, .003, .064)
        add(out, .008, .62 * contact(rng, base, tail, .15))
        add(out, .013, .47 * contact(rng, 63, .055, .04))
        add(out, .019, .46 * contact(rng, 477, .015, .57))
        add(out, .043, .20 * contact(rng, 628, .013, .6))
        if name == "niva_door":
            add(out, .057, .082 * surface(rng, .087, 1190, 3470, 300))
            shut = time(.54) * 0
            add(shut, 0, .13 * surface(rng, .105, 120, 690, 480))
            add(shut, .078, out)
            out = shut
        else:
            add(out, .028, .27 * band(rng, len(t), 432, 740) * decay(t, .003, .064))
            add(out, .084, .124 * contact(rng, 346, .028, .58))
        save(name, out, .096)

    catch = time(.177) * 0
    add(catch, 0, contact(rng, 691, .011, .74))
    add(catch, .046, .77 * contact(rng, 261, .019, .41))
    save("niva_catch", catch)

    # The ratchet teeth pass the pawl on the way up only.
    for setting in (False, True):
        brake = time(.343) * 0
        add(brake, 0, .30 * surface(rng, .186, 168, 1370, 175))
        if setting:
            for i, at in enumerate((.019, .065, .104, .138, .171)):
                add(brake, at, .46 * contact(rng, 657 + i * 19, .009, .82))
        else:
            add(brake, .002, .68 * contact(rng, 854, .010, .54))
        add(brake, .194, .62 * contact(rng, 193 if setting else 126, .023, .26))
        save("niva_brake_on" if setting else "niva_brake_off", brake)

    # Starter freewheel releases as the 550 ms engine warm-up ends. The
    # continuous engine note is already produced by VehicleMechanicalAudio.
    t = time(.56)
    pulse = np.sin(TAU * (5.55*t + 1.8*t*t) + .21)
    phase = TAU * np.cumsum(158 + 98*t - 18*pulse) / RATE
    whirr = .11*np.sin(phase) + .093*np.sin(phase*2) + .075*np.sin(phase*5)
    envelope = np.interp(t, [0, .041, .063, .36, .424, .495, .56], [0, 0, .8, 1, .78, 0, 0])
    crank = envelope * ((.64 + .39*pulse) * (whirr + .236*band(rng, len(t), 125, 950))
                        + .066*band(rng, len(t), 1360, 3280))
    for at in (.078, .259, .402):
        add(crank, at, .47 * contact(rng, 84, .043, .14))
    add(crank, .001, .52 * contact(rng, 471, .016, .6))
    add(crank, .466, .27 * contact(rng, 526, .014, .77))
    save("niva_start", crank, .111)


def actions():
    rng = np.random.default_rng(86491)
    for name, pitch, spacing, tail in (
        ("knuckles", 149, .166, .047), ("through_door", 98, 0, .067),
        ("switch", 704, .039, .008), ("keycap", 472, .068, .013),
        ("button", 369, .044, .014), ("plank", 108, .027, .068),
        ("box_lift", 231, .092, .029), ("box_set", 114, .048, .052),
        ("book_close", 129, .035, .042), ("bag_set", 94, .025, .049),
    ):
        out = time(tail*8 + spacing) * 0
        add(out, 0, contact(rng, pitch, tail, .22 if pitch < 150 else .8))
        if spacing:
            add(out, spacing, contact(rng, pitch * .86, tail, .32)
                * (.89 if name == "knuckles" else .48))
        if name in ("bag_set", "box_lift", "book_close", "box_set"):
            add(out, .012, .34 * surface(rng, .16, 480, 3400, 270))
        if name == "bag_set":
            add(out, .104, .16 * contact(rng, 857, .022))
        if name == "through_door":
            out = signal.sosfilt(signal.butter(2, 730, fs=RATE, output="sos"), out)
        save(name, out, .095)

    for name, length, low, high, grain, strokes in (
        ("page", .52, 1400, 8300, 208, [(0, .31), (.17, .30), (.32, .13)]),
        ("prints", .58, 950, 5600, 290, [(0, .25), (.14, .28), (.29, .26)]),
        ("pencil", .46, 2100, 6600, 540, [(0, .081), (.09, .11), (.22, .066), (.31, .12)]),
        ("strap", .46, 420, 2860, 173, [(0, .21), (.10, .32)]),
        ("leaves", .32, 800, 7300, 95, [(0, .17), (.09, .21)]),
    ):
        out = time(length) * 0
        for at, duration in strokes:
            add(out, at, surface(rng, duration, low, high, grain))
        if name == "page":
            add(out, .33, .28 * contact(rng, 164, .021))
        if name == "strap":
            add(out, .28, .4 * contact(rng, 895, .021))
        save(name, out, .075)

    # A loose pin rubs, catches twice and comes against the frame.
    out = time(.63) * 0
    add(out, 0, .45 * contact(rng, 328, .024))
    for at, pitch, length in ((.035, 750, .11), (.118, 910, .18), (.31, 630, .095)):
        t = time(length)
        phase = TAU * pitch * (t + .42*t*t + .00023*np.sin(97*t))
        add(out, at, .17 * np.sin(np.pi*t/length)**2 * (np.sin(phase)
            + .35*np.sin(2.07*phase) + .20*band(rng, len(t), 970, 4200)))
    add(out, .42, .69 * contact(rng, 175, .032))
    save("shutter", out)

    # A board dips once, with a spray of little rising bubble resonances.
    t = time(1.18)
    water = band(rng, len(t), 90, 620) * decay(t, .013, .146)
    water += .65 * band(rng, len(t), 860, 6700) * decay(t, .041, .174)
    for _ in range(58):
        at = rng.exponential(.167)
        u = time(.12)
        freq = rng.uniform(380, 3600)
        bubble = np.sin(TAU * freq * (u + 2.7*u*u)) * decay(u, .0011, .011)
        add(water, at, rng.uniform(.17, 1.25) * bubble * np.exp(-at*2.7))
    save("ripple", water, .081)


def canopy(autumn):
    """Stereo tree line. Share the low air and decorrelate the high leaves."""
    rng = np.random.default_rng(931 if autumn else 295)
    duration = 39 if autumn else 33
    t = time(duration + 2)
    air = band(rng, len(t), 82, 435)
    gust = np.zeros_like(t)
    for i in range(19):
        at = rng.uniform(-3, duration+2)
        gust += rng.uniform(.1, .7) * np.exp(-((t-at)/rng.uniform(.4, 2.2))**2)
    stereo = []
    for side in (-1, 1):
        turn = .83 + .15 * side * np.sin(1.12*t + np.sin(.38*t))
        channel = (.46 + gust*.23) * air + .26 * band(rng, len(t), 168, 790)
        channel += turn * (.14 + gust*.38) * band(rng, len(t), 610, 2360)
        if autumn:
            channel += turn * gust*.19 * band(rng, len(t), 1950, 6600)
            for _ in range(66):
                at = rng.uniform(0, duration+2)
                add(channel, at, .53 * surface(rng, rng.uniform(.11, .46), 910, 5400, 134))
        # Join the pre-roll to the tail. The next sample follows pre-roll exactly.
        angle = np.linspace(0, TAU/4, RATE*2)
        channel[-2*RATE:] = np.cos(angle)*channel[-2*RATE:] + np.sin(angle)*channel[:2*RATE]
        stereo.append(channel[2*RATE:])
    save("autumn_air" if autumn else "still_air", np.stack(stereo, axis=1), .032, loop=True)


def music():
    # A short original title phrase for two felted courses, in free time.
    rng = np.random.default_rng(2007)
    track = time(18) * 0
    for at, midi, weight in (
        (.13, 45, .60), (.21, 52, .36), (.58, 64, .69), (1.45, 69, .62),
        (2.18, 71, .47), (3.61, 60, .51), (3.72, 67, .57), (5.46, 41, .56),
        (5.53, 48, .34), (5.75, 64, .59), (6.61, 69, .57), (7.42, 72, .43),
        (8.81, 50, .41), (8.89, 57, .39), (9.17, 71, .41), (10.53, 67, .39),
        (11.93, 45, .45), (12.08, 64, .38), (12.62, 69, .30)):
        hz = 440 * 2**((midi-69)/12)
        t = time(6)
        note = .15 * band(rng, len(t), 156, 1400) * decay(t, .004, .023)
        for k in range(1, 11):
            phase = TAU * hz * k * (1 + .00013*k*k) * t
            hammer = np.sin(k*.67) / k**1.56
            note += hammer * (.68 * np.sin(phase) + .32 * np.sin(phase*1.0016)) * decay(
                t, .006, (160/hz)**.26 * 1.57/k**.79)
        add(track, at, weight * note)
    for length, volume in ((.041, .13), (.077, .073), (.125, .04)):
        add(track, length, volume * track.copy())
    stereo = []
    for _ in range(2):
        t = time(2.45)
        room = band(rng, len(t), 110, 3400) * decay(t, .034, .39)
        room *= .34/np.linalg.norm(room)
        stereo.append(track + signal.fftconvolve(track, room)[:len(track)])
    title = np.stack(stereo, axis=1)
    title[-2*RATE:] *= np.linspace(1., 0., 2*RATE)[:, None]
    save("title", title, .086, loop=True)


def rowan():
    """Original shop tune. Talyan-like beating reeds and a breathy flute.

    Two 12-bar strains. The second swaps the players and ornaments the cadence.
    Pitches are MIDI, onsets in eighths. A missing bar end is a breath.
    """
    rng = np.random.default_rng(411)
    phrase = [
        [(0, 66), (2, 69), (3, 71), (4, 69), (6, 66), (7, 64)],
        [(0, 62), (3, 64), (4, 66), (6, 64)],
        [(0, 59), (2, 62), (3, 64), (4, 66), (5, 64), (6, 62)],
        [(0, 64), (3, 66), (4, 64), (6, None)],
        [(0, 66), (1, 69), (2, 71), (4, 74), (7, 71)],
        [(0, 69), (3, 66), (4, 69), (6, 71)],
        [(0, 66), (2, 64), (3, 62), (4, 64), (6, 59)],
        [(0, 62), (5, None), (6, 69), (7, 71)],
        [(0, 74), (3, 71), (4, 69), (6, 66)],
        [(0, 71), (2, 69), (3, 66), (4, 64), (6, 66)],
        [(0, 69), (2, 66), (3, 64), (4, 62), (6, 59), (7, 62)],
        [(0, 64), (2, 62), (6, None)],
    ]
    roots = [38, 38, 35, 33, 35, 38, 33, 38, 43, 35, 33, 38]
    chords = {38: (54, 57, 62), 35: (54, 59, 62), 33: (52, 57, 59), 43: (55, 59, 62)}
    tick = 60 / 96 / 2
    size = round(24 * 8 * tick * RATE)
    track = np.zeros(size + 3*RATE)

    def voice(at, pitch, duration, level, kind):
        t = time(duration + .22)
        hz = 440 * 2**((pitch-69)/12)
        bend = (.0026 if kind == "flute" else .0012) * np.sin(TAU*5.2*t) * np.minimum(1, t*3)
        phase = TAU*hz*(t + np.cumsum(bend)/RATE + .0013*np.exp(-t/.042))
        sustain = np.exp(-np.maximum(t-duration, 0)/.032)
        if kind == "bass":
            y = (np.sin(phase) + .43*np.sin(2*phase) + .17*np.sin(3*phase))*decay(t, .008, .29)
            y += .035*band(rng, len(t), 212, 1340)*decay(t, .002, .022)
        elif kind == "flute":
            y = np.sin(phase) + .23*np.sin(2*phase) + .11*np.sin(3*phase)
            y += (.04 + .15*np.exp(-t/.062))*band(rng, len(t), 760, 4580)
            y *= (1-np.exp(-t/.038))*(.84+.16*np.sin(4*t))
        else:
            y = np.zeros_like(t)
            for h, amp in enumerate((1, .52, .26, .21, .075, .09, .04, .025), 1):
                y += amp*(.64*np.sin(h*phase) + .36*np.sin(h*phase*1.0045))
            y *= (1-np.exp(-t/.021))*(.79+.18*np.sin(6*t)) * np.exp(-.32*t)
            y += .035*band(rng, len(t), 380, 2400)*decay(t, .001, .009)
        add(track, at, level*rng.uniform(.94, 1.05)*y*sustain)

    for bar in range(24):
        b = bar % 12
        start = bar*8*tick+.015
        root = roots[b]
        for i in (0, 4):
            if b == 11 and i == 4:
                continue
            voice(start+i*tick, root if i == 0 else root+7, .48, .54, "bass")
            for k, pitch in enumerate(chords[root]):
                voice(start+(i+2)*tick+.012*k, pitch, .18, .135, "reed")
        notes = phrase[b]
        if bar == 23:
            notes = [(0, 64), (1, 66), (2, 62), (7, None)]
        flute = (bar >= 12) != (b in (3, 6, 7))
        for j, (i, pitch) in enumerate(notes):
            if pitch is None:
                continue
            at = start+i*tick+(i%2)*.018+rng.uniform(-.009, .009)
            length = (notes[j+1][0] if j+1 < len(notes) else 8)-i
            timbre = "flute" if flute else "reed"
            midi = pitch+12 if flute else pitch
            if length >= 2 and (bar+j) % 3 == 1:
                step = 3 if pitch in (66, 71, 59) else 2
                voice(at, midi+step, .043, .30, timbre)
                at += .065
            voice(at, midi, start+(i+length)*tick-at-.05, .63 if flute else .77, timbre)
    # Circular early reflections and short room tail, including the final release.
    dry = track[:size].copy()
    dry[:len(track)-size] += track[size:]
    t = time(.98)
    room = band(rng, len(t), 145, 4900)*decay(t, .021, .162)
    wet = signal.fftconvolve(dry, .27*room/np.linalg.norm(room))
    dry += wet[:size] + .1*np.roll(dry, round(.056*RATE))
    dry[:len(wet)-size] += wet[size:]
    save("rowan", dry, .097, loop=True, directory=OUT.parent / "milash")


if __name__ == "__main__":
    niva()
    actions()
    canopy(False)
    canopy(True)
    music()
    rowan()
