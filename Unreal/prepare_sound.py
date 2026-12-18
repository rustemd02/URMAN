"""Stage the village's mono PCM16 clips for Unreal from original assets."""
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
    files.extend(ACT / "foley/forest" / (name+".wav") for name in ("owl_tawny","brush_rustle"))
    files.extend(ACT / "foley" / (name+".wav") for name in ("knuckles","ripple","shutter"))
    files.append(ACT / "sound_mood/tv_static.wav")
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


def score(temp):
    import numpy as np
    from scipy.signal import butter, sosfilt, resample
    from scipy.io import wavfile

    def read(src):
        rate,x=wavfile.read(src)
        x=x.astype(float)
        if x.ndim==2:x=x.mean(axis=1)
        return resample(x,round(len(x)*24000/rate))/max(abs(x).max(),1)
    def write(name,x):
        dest=Path(temp)/(name+".wav")
        wavfile.write(dest,24000,(x*(25400/max(abs(x).max(),.01))).astype(np.int16))
        verify(dest)
    def band(x,lo,hi):
        return sosfilt(butter(3,[lo,hi],fs=24000,btype="bandpass",output="sos"),x)

    # Local preview only. See the existing sound_mood credits for recording rights.
    tv=read(ACT/"sound_mood/song_kubalek.wav")
    t=np.arange(len(tv))/24000
    tv=np.interp(t+.00048*np.sin(t*23)+.002*np.sin(4*t),t,tv)
    tv=np.tanh(band(tv,200,3950)*2.1)*.52+.009*np.sin(2*np.pi*100*t)
    tv[:1200]*=np.linspace(0,1,1200)
    tv[-2400:]*=np.linspace(1,0,2400)
    write("KitchenTV",tv)

    # Local guide pronunciation for Кире бир. Do not distribute system voice output.
    raw=Path(temp)/"guide.aiff"
    subprocess.run(["say","-v","Milena","-r","127","-o",str(raw),"Кирэ́ би́р!"],check=True)
    converted=Path(temp)/"guide.wav"
    subprocess.run(["afconvert","-f","WAVE","-d","LEI16@24000","-c","1",str(raw),str(converted)],check=True)
    x=read(converted)
    converted.unlink()
    if len(x)<7000: raise ValueError("macOS speech synthesis unavailable")
    x=resample(x,int(len(x)*1.17))
    rng=np.random.default_rng(216)
    noise=rng.standard_normal(len(x))
    breath=np.zeros_like(x)
    for lo,hi in [(180,460),(460,820),(820,1450),(1450,2200),(2200,3800),(3800,7600)]:
        env=sosfilt(butter(2,44,fs=24000,output="sos"),np.abs(band(x,lo,hi)))
        breath+=env*band(noise,lo,hi)*np.sqrt(12000/(hi-lo))
    y=np.pad(.48*x+breath,(0,9400))
    y+=.24*np.roll(y,834)+.13*np.roll(y,2917)+.09*np.roll(y,5143)
    write("KireBir",y)


def main():
    clips = sources()
    if len(clips) != 30:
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
        score(temp)
        for dest in Path(temp).glob("*.wav"):
            dest.replace(OUT / dest.name)

    staged = {p.stem for p in OUT.glob("*.wav")}
    if staged != set(clips)|{"KireBir","KitchenTV"}:
        raise ValueError(f"Unexpected staging difference: {staged.symmetric_difference(clips)}")
    for name in sorted(staged):
        print(f"{name}: {verify(OUT / (name + '.wav')):.2f} s")
    print(f"Verified {len(staged)} mono PCM16 files in {OUT}")


if __name__ == "__main__":
    main()
