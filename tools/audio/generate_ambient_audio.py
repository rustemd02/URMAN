#!/usr/bin/env python3
"""Prepare the legacy water ambience and the separate W02 summer river.

Rebuild just the print with NumPy from the repository root:
python3 -c 'from tools.audio.generate_ambient_audio import write_photo_river; write_photo_river()'
"""

from __future__ import annotations

import math
import random
import wave
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game/assets/audio"
SAMPLE_RATE = 24_000
DURATION_SECONDS = 8


def smooth_noise(rng: random.Random, count: int, stride: int) -> list[float]:
    anchors = [rng.uniform(-1.0, 1.0) for _ in range(count // stride + 2)]
    values: list[float] = []
    for index in range(count):
        left = index // stride
        blend = (index % stride) / stride
        eased = blend * blend * (3.0 - 2.0 * blend)
        values.append(anchors[left] * (1.0 - eased) + anchors[left + 1] * eased)
    return values[:count]


def make_stem(kind: str, seed: int) -> list[float]:
    count = SAMPLE_RATE * DURATION_SECONDS
    rng = random.Random(seed)
    slow = smooth_noise(rng, count, SAMPLE_RATE // 3)
    detail = smooth_noise(rng, count, SAMPLE_RATE // 80)
    samples: list[float] = []
    for index in range(count):
        t = index / SAMPLE_RATE
        if kind == "water_edge":
            ripple = 0.045 * slow[index] + 0.035 * detail[index]
            shimmer = 0.018 * math.sin(2.0 * math.pi * (310 + 22 * math.sin(t * 0.8)) * t)
            value = ripple + shimmer
        else:
            raise ValueError(kind)

        # Short equal-power fades make the stems safe to loop in-engine.
        fade = min(1.0, index / (SAMPLE_RATE * 0.12), (count - index - 1) / (SAMPLE_RATE * 0.12))
        samples.append(max(-0.22, min(0.22, value * fade)))
    return samples


def write_wav(path: Path, samples: list[float]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as stream:
        stream.setnchannels(1)
        stream.setsampwidth(2)
        stream.setframerate(SAMPLE_RATE)
        frames = bytearray()
        for sample in samples:
            frames.extend(int(sample * 32767).to_bytes(2, "little", signed=True))
        stream.writeframes(frames)


def recording(name):
    import numpy as np

    with wave.open(str(OUT / (name + ".wav")), "rb") as stream:
        if (stream.getnchannels(), stream.getsampwidth(), stream.getframerate()) != (1, 2, SAMPLE_RATE):
            raise ValueError(f"{name}: expected mono PCM16 at {SAMPLE_RATE} Hz")
        return np.frombuffer(stream.readframes(stream.getnframes()), "<i2").astype(float) / 32768


def write_river_wake() -> None:
    """Moving mono source for the W02 pass. CC0 pour by AardsReal and wet
    step by RutgerMuller. See act1/{banya,bath_spirit}/credits.json.
    """
    import numpy as np

    rate = SAMPLE_RATE
    rng = np.random.default_rng(3112026)
    water = recording("act1/banya/water_scoop")
    spray = recording("act1/bath_spirit/spirit_wet_step")[round(.24 * rate):]
    wake = np.zeros(6 * rate)

    def wash(at, duration, count, speed, width, gain, material=spray):
        # A change in the depth of the displaced water changes both the
        # length and the pitch of the little breaking waves.
        for _ in range(count):
            age = rng.random()
            start = round(rate * (at + duration * age))
            scale = speed * rng.uniform(.72, 1.24)
            size = round(rate * width * rng.uniform(.6, 1.2))
            offset = rng.uniform(0, len(material) - size * scale)
            grain = np.interp(offset + scale * np.arange(size), np.arange(len(material)), material)
            grain *= np.hanning(size)
            grain *= gain * (1 - age)**1.4 / max(.013, grain.std())
            wake[start:start + size] += grain

    # A small breach, then the comb draws the wet lock through its teeth.
    wash(.0, .32, 24, .62, .18, .017)
    wash(.06, .29, 11, .83, .13, .021, water)
    wash(.54, 1.38, 84, 1.21, .075, .013)

    # The hem sweeps round. At 3.2 s she begins to sink. The head crosses
    # the surface near 4.65 s; the last beads land before the wake clears.
    wash(1.13, 1.97, 52, .43, .48, .014)
    wash(1.49, 1.09, 28, .82, .19, .023, water)
    wash(3.21, 1.61, 58, .34, .57, .013)
    wash(3.42, 1.16, 22, .71, .35, .014, water)
    wash(4.29, .72, 42, .27, .61, .020)
    wash(4.49, .85, 23, .57, .27, .026, water)
    wash(4.76, 1.0, 25, .79, .19, .018)
    # Follow the displacement with a diffuse wash. Keep the individual
    # drops articulate without repeating the hard slap of the source step.
    window = np.hanning(round(rate * .15))
    depth = np.sqrt(np.convolve(wake**2, window / window.sum(), mode="same"))
    freq = np.fft.rfftfreq(len(wake), 1 / rate)
    flow = np.fft.rfft(rng.normal(size=len(wake))) * (freq / (freq + 90))**2 / (1 + (freq / 670)**1.65)
    current = np.fft.irfft(flow)
    wake = .61 * wake + .58 * depth * current / current.std()
    for at, pitch, strength in ((.76, 1.05, .30), (1.12, .89, .22), (1.67, .69, .16), (5.35, .68, .14)):
        edge = np.arange(round(.14 * rate))
        drop = np.interp(.061 * rate + (edge - len(edge)/2) * pitch, np.arange(len(water)), water)
        start = round(at * rate)
        wake[start:start + len(edge)] += drop * np.hanning(len(edge)) * strength
    wake = np.tanh(wake * 2.8)
    wake[:960] *= np.linspace(0, 1, 960)
    write_wav(OUT / "act1/foley/river_wake.wav", wake * (.77 / np.abs(wake).max()))


def write_photo_river() -> None:
    """Stereo current and small wakes against the piles. Use only shipped PCM."""
    import numpy as np

    rate = SAMPLE_RATE
    frames, overlap = 47 * rate, 2 * rate
    size = frames + overlap
    rng = np.random.default_rng(20261230)

    # Keep one distant bank across both ears. The meadow carries its own birds.
    air = recording("kara_urman_edge_ambience")[62*rate:62*rate+size]
    meadow = recording("photoworld_common_meadow")[12*rate:12*rate+size]
    bank = .25 * air + .14 * meadow
    water = recording("act1/banya/water_scoop")
    mix = np.zeros((size, 2))
    for channel in range(2):
        # A soft, broad current with slow changes in depth, no fixed pitches.
        freq = np.fft.rfftfreq(size, 1/rate)
        spectrum = np.fft.rfft(rng.normal(size=size))
        spectrum *= (freq / (freq + 105))**2 / (1 + (freq / 520)**1.5)
        current = np.fft.irfft(spectrum, n=size)
        depth = np.interp(np.arange(size), np.linspace(0, size, 56), rng.uniform(.68, 1.24, 56))
        mix[:, channel] = bank + .013 * depth * current / current.std()

    # Re-cut the recorded water into overlapping, differently sized splashes.
    # Several wavelets break together on one side, then recede into the flow.
    def splash(at, pan, gain, speed):
        count = min(int(rate * rng.uniform(.08, .27)), size - at)
        if count <= 0:
            return
        start = rng.uniform(.035 * rate, len(water) - speed * count)
        grain = np.interp(start + speed * np.arange(count), np.arange(len(water)), water)
        grain *= np.hanning(count)
        grain /= max(.012, grain.std())
        mix[at:at+count] += gain * grain[:, None] * np.sqrt([1 - pan, 1 + pan])

    for _ in range(2800):
        splash(rng.integers(size), rng.uniform(-.88, .88), rng.uniform(.001, .0045), rng.uniform(.38, 1.16))
    at = 0.
    while at < size / rate:
        side, strength = rng.uniform(-.7, .7), rng.uniform(.004, .013)
        for _ in range(rng.integers(5, 14)):
            lag = rng.exponential(.15)
            splash(int(rate * (at + lag)), side, strength * np.exp(-lag / .25), rng.uniform(.32, .82))
        at += rng.uniform(.87, 3.25)

    # Equal power join ends on the sample immediately before the untouched flow.
    phase = np.linspace(0, np.pi / 2, overlap)[:, None]
    mix[:overlap] = mix[frames:] * np.cos(phase) + mix[:overlap] * np.sin(phase)
    # Enter the photograph between two wakes, with a quiet native loop boundary.
    mix = np.roll(mix[:frames], -34 * rate, axis=0)
    mix *= min(.026 / np.sqrt(np.mean(mix**2)), .62 / np.abs(mix).max())
    with wave.open(str(OUT / "act1/foley/river_piles.wav"), "wb") as stream:
        stream.setparams((2, 2, rate, 0, "NONE", ""))
        stream.writeframes(np.rint(mix * 32767).astype("<i2").tobytes())


def main() -> None:
    stems = {
        "water_edge_ambience.wav": ("water_edge", 4404),
    }
    for filename, (kind, seed) in stems.items():
        write_wav(OUT / filename, make_stem(kind, seed))
        print(f"ambient-audio: {filename} {SAMPLE_RATE}Hz/{DURATION_SECONDS}s seed={seed}")
    write_photo_river()
    write_river_wake()


if __name__ == "__main__":
    main()
