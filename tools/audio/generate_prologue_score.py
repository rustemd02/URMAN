"""Render the coach and river cues, album and camera with URMAN's own foley.

The felt strings and metal contacts come from eng/compose_foley.py. No
recordings of other performers, speech or external instruments are used.
"""
from pathlib import Path
import wave

import numpy as np


FOLEY = Path(__file__).resolve().parents[2] / "game/assets/audio/act1/foley"
RATE = 24000
TAU = np.pi * 2


def source(name):
    with wave.open(str(FOLEY / f"{name}.wav"), "rb") as f:
        assert f.getframerate() == RATE and f.getsampwidth() == 2
        x = np.frombuffer(f.readframes(f.getnframes()), "<i2") / 32768
        return x.reshape(-1, f.getnchannels())


def save(name, x):
    assert np.all(np.isfinite(x)) and 0 < np.abs(x).max() < 1
    with wave.open(str(FOLEY / f"{name}.wav"), "wb") as f:
        f.setparams((x.shape[1], 2, RATE, 0, "NONE", ""))
        f.writeframes(np.rint(x * 32767).astype("<i2").tobytes())


def insert(track, at, part):
    start = round(at * RATE)
    track[start:start+len(part)] += part


def rise(t, start, end):
    return .5 - .5*np.cos(np.pi*np.clip((t-start)/(end-start), 0, 1))


def bowed(track, rng, at, length, pitches, level):
    # Stagger the desks. Every bow starts slightly flat, settles and gains vibrato.
    t = np.arange(round(length * RATE)) / RATE
    arc = rise(t, 0, length*.6) * (1-rise(t, length*.69, length))
    for seat, pitch in enumerate(pitches):
        for side in (-1, 1):
            hz = 440 * 2**((pitch-69+rng.normal(0, .051))/12)
            vibrato = np.sin(TAU*rng.uniform(4.4, 5.3)*t) * arc
            phase = np.cumsum(TAU*hz/RATE * (1-.013*np.exp(-t/.106)+.005*vibrato))
            tone = np.zeros_like(t)
            for h in range(1, 16):
                body = .56 + .7*np.exp(-((h*hz-358)/190)**2)
                tone += np.sin(h*phase+rng.uniform(-.3, .3)) * (body/h**1.25) * (.8+.2*arc)**h
            pan = .53*side + .22*np.sin(seat*2.7)
            gain = level * arc * (1 if seat < 2 else .65)
            insert(track, at+rng.uniform(0, .055), (tone*gain)[:, None]*np.sqrt([1-pan, 1+pan]))


def score():
    rng = np.random.default_rng(41309)
    t = np.arange(21 * RATE) / RATE
    cue = np.zeros((len(t), 2))
    # The felt motif answers the menu an octave down, then at its original pitch.
    title = source("title")
    low = title[:round(3.43*RATE)].repeat(2, axis=0)
    insert(cue, .28, low*.47 * (1-rise(t[:len(low)], 5.1, 6.85))[:, None])
    high = title[round(5.3*RATE):round(8.76*RATE)]
    local = t[:len(high)]
    insert(cue, 5.14, high*.29 * (rise(local, 0, .12)*(1-rise(local, 2.64, 3.45)))[:, None])
    # The title answers with the last A–E–A from the menu, doubling only
    # the top A an octave higher as the letters come into the light.
    answer = title[round(11.82*RATE):round(15.86*RATE)]
    insert(cue, 16.94, answer*.83 * rise(t[:len(answer)], 0, .1)[:, None])
    glint = answer[round(.68*RATE)::2]
    insert(cue, 17.66, glint*.49 * rise(t[:len(glint)], 0, .076)[:, None])
    for chord in (
        (.23, 4.1, (33, 52, 59, 64), .039),
        (4.72, 4.56, (29, 48, 57, 64), .042),
        (7.06, 3.84, (38, 45, 53, 60), .027),
        (9.67, 3.05, (31, 50, 59, 67), .057),
        (11.41, 3.54, (33, 45, 52, 59, 64, 69), .098),
        (16.37, 4.49, (45, 64), .056),
    ):
        bowed(cue, rng, *chord)
    # The spacing of the drum strokes contracts as the piers draw together.
    beat = t[:RATE*2]
    skin = sum(np.sin(TAU*55*f*(beat-.021*np.exp(-beat/.052))) * np.exp(-beat*f/.56)/f
               for f in (1, 1.51, 2.16, 3.39))
    for start, weight in ((.76, .13), (5.16, .1), (10.13, .22), (11.61, .19), (12.52, .33), (17.67, .205)):
        insert(cue, start, (weight*skin*rise(beat, 0, .012))[:, None])
    # A shared hall with different late reflections at either ear.
    direct = np.fft.rfft(cue.mean(axis=1), n=2**20)
    for channel in cue.T:
        room = rng.normal(size=len(beat))*rise(beat, .021, .1)*np.exp(-beat/.46)
        ir = np.fft.rfft(room / np.linalg.norm(room), n=2**20)
        channel += .76*np.fft.irfft(direct*ir)[:len(t)]
    # Leave space for the two SMS chimes and sever the tail before the shutter.
    for ping in (4.4, 9.55):
        cue *= (1-.51*np.exp(-((t-ping)/.36)**2))[:, None]
    cue *= (1-rise(t, 13.95, 14.37)+rise(t, 16.64, 17.29)-rise(t, 19.65, 20.95))[:, None]
    cue = np.tanh(cue*1.35)
    save("coach_score", cue * (.79 / np.abs(cue).max()))


def release():
    # Two curtains, then the softer mirror return. The existing shutter.wav
    # is the loose wooden shutter of a house.
    x = np.zeros((round(.34*RATE), 1))
    insert(x, 0, source("switch")[::2]*.59)
    insert(x, .014, source("niva_catch")[::2]*.83)
    insert(x, .031, source("prints")[:round(.19*RATE):2]*.32)
    insert(x, .09, source("niva_catch")*.77)
    insert(x, .105, source("keycap")*.35)
    save("camera_curtain", x*(.81/np.abs(x).max()))


def album():
    # A stiff cover turns before the paper settles against it.
    x = np.zeros((round(.68*RATE), 1))
    insert(x, 0, source("strap")*.24)
    paper = source("prints")[:round(.25*RATE)].repeat(2, axis=0)
    insert(x, .12, paper*(1-rise(np.arange(len(paper))/RATE, .29, .50))[:, None]*.34)
    insert(x, .28, source("book_close")*.48)
    x[-1200:] *= np.linspace(1., 0., 1200)[:, None]
    save("album_open", x)


def river():
    # The upper pair of notes hangs over the print. A low string answers
    # where the children sat, leaving the ripples alone at the end.
    rng = np.random.default_rng(43019)
    t = np.arange(7*RATE)/RATE
    cue = np.zeros((len(t), 2))
    title = source("title")
    answer = title[round(11.82*RATE):]
    insert(cue, .18, answer[::2]*.38)
    insert(cue, 1.17, answer[:round(2.85*RATE)].repeat(2, axis=0)*.48)
    bowed(cue, rng, .02, 2.92, (45, 59, 64), .043)
    bowed(cue, rng, 1.49, 4.77, (38, 45, 52, 69), .021)
    direct = np.fft.rfft(cue.mean(axis=1), n=2**18)
    for channel, delay in zip(cue.T, (.33, .47)):
        local = t[:RATE*3]
        room = rng.normal(size=len(local))*rise(local, .024, delay)*np.exp(-local/.63)
        ir = np.fft.rfft(room / np.linalg.norm(room), n=2**18)
        channel += .62*np.fft.irfft(direct*ir)[:len(t)]
    cue *= (rise(t, 0, .28)*(1-rise(t, 3.65, 6.78)))[:, None]
    save("river_memory", cue*(.68/np.abs(cue).max()))


if __name__ == "__main__":
    score()
    release()
    album()
    river()
