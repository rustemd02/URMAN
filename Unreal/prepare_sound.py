"""Stage the village's 24 mono PCM16 clips for Unreal from original assets."""
import shutil
import subprocess
import tempfile
import wave
from pathlib import Path

HERE = Path(__file__).resolve().parent
GAME = HERE.parent / "game"
VALLEY = GAME / "scenes/valley"
AUDIO = GAME / "assets/audio"
ACT = AUDIO / "act1"
OUT = HERE / "Staging/Sounds"


def sources():
    files = [
        VALLEY / "dusk_return.wav",
        AUDIO / "kara_urman_edge_ambience.wav",
        AUDIO / "water_edge_ambience.wav",
    ]
    files.extend(ACT / "sound_mood" / (name + ".wav") for name in
                 ("tv_movie", "village_dread_layer", "gate_squeak", "dog_distant"))
    files.extend(ACT / "foley/forest" / (name + ".wav") for name in
                 ("fox_scream", "branch_crack"))
    files.extend(ACT / "footsteps" / f"step_{surface}_{n:02d}.wav"
                 for surface in ("grass", "mud", "wood", "wet_road") for n in range(3))
    return {**{p.stem: p for p in files},
            "LakeLaugh": VALLEY / "dusk_lake_voice.mp3",
            "Metal": ACT / "foley/metal_rattle.wav",
            "Splash": ACT / "banya/water_scoop.wav"}


def verify(path):
    with wave.open(str(path), "rb") as wav:
        if (wav.getnchannels(), wav.getsampwidth(), wav.getcomptype()) != (1, 2, "NONE"):
            raise ValueError(f"{path}: expected uncompressed mono PCM16")
        frames = wav.getnframes()
        data = wav.readframes(frames)
        if not frames or len(data) != frames * 2 or not any(data):
            raise ValueError(f"{path}: empty, silent or truncated audio")
        return frames / wav.getframerate()


def main():
    clips = sources()
    if len(clips) != 24:
        raise ValueError("Unexpected source count")
    OUT.mkdir(exist_ok=True, parents=True)
    with tempfile.TemporaryDirectory(dir=OUT.parent) as temp:
        for name, src in clips.items():
            dest = Path(temp) / (name + ".wav")
            if src.suffix == ".wav":
                try:
                    verify(src)
                except (wave.Error, ValueError):
                    pass
                else:
                    shutil.copyfile(src, dest)
            if not dest.exists():
                subprocess.run(["afconvert", "-f", "WAVE", "-d", "LEI16", "-c", "1",
                                str(src), str(dest)], check=True)
            verify(dest)
        for dest in Path(temp).glob("*.wav"):
            dest.replace(OUT / dest.name)

    staged = {p.stem for p in OUT.glob("*.wav")}
    if staged != set(clips):
        raise ValueError(f"Unexpected staging difference: {staged.symmetric_difference(clips)}")
    for name in sorted(staged):
        print(f"{name}: {verify(OUT / (name + '.wav')):.2f} s")
    print(f"Verified {len(staged)} mono PCM16 files in {OUT}")


if __name__ == "__main__":
    main()
