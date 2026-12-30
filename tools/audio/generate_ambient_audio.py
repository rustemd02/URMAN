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


def write_photo_river() -> None:
    """Stereo current and small wakes against the piles. Use only shipped PCM."""
    import numpy as np

    rate = SAMPLE_RATE
    frames, overlap = 47 * rate, 2 * rate
    size = frames + overlap
    rng = np.random.default_rng(20261230)

    def recording(name):
        with wave.open(str(OUT / (name + ".wav")), "rb") as stream:
            if (stream.getnchannels(), stream.getsampwidth(), stream.getframerate()) != (1, 2, rate):
                raise ValueError(f"{name}: expected mono PCM16 at {rate} Hz")
            return np.frombuffer(stream.readframes(stream.getnframes()), "<i2").astype(float) / 32768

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


if __name__ == "__main__":
    main()
