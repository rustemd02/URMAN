"""Bake the 15 static landmarks in an imported, built Godot .NET checkout."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

GAME = Path(__file__).resolve().parents[2]
LANDMARKS = ("babai milash mosque school club post office police bakery dairy "
             "forestry bath council fap zirat").split()


def prepare(engine):
    override = GAME / "override.cfg"
    profile = "URMAN-WinterBake-" + uuid.uuid4().hex
    config = ('[application]\nconfig/use_custom_user_dir=true\n'
              f'config/custom_user_dir_name="{profile}"\n'
              '[autoload]\nWinterLandmarks="*res://scenes/valley/WinterLandmarks.cs"\n')
    outputs = [GAME / ".godot" / f"valley-{key}.scn" for key in LANDMARKS]
    previous = {p: p.stat().st_mtime_ns if p.exists() else None for p in outputs}
    with tempfile.TemporaryDirectory(prefix="urman-winter-") as work:
        env = dict(os.environ, URMAN_VIEW_ZONE="village_day", URMAN_VIEW_FOV="65",
                   URMAN_LIGHT="day", URMAN_SEASON="winter", URMAN_WINTER_BAKE="1",
                   URMAN_VIEW_CAPTURE=work, URMAN_VIEW_POINTS="street:0,1.04,9>0,1.1,29",
                   DOTNET_gcConcurrent="0")
        # Never replace a developer's existing preferences. Use a one-off app
        # directory and point the guard at this isolated home as well.
        if sys.platform == "darwin" or sys.platform.startswith("linux"):
            env["HOME"] = work
            env["XDG_DATA_HOME"] = str(Path(work) / "data")
        else:
            env["APPDATA"] = str(Path(work) / "data")
        if sys.platform == "darwin":
            userdata = Path(work) / "Library/Application Support" / profile
        else:
            userdata = Path(work) / "data" / profile
        with override.open("x", encoding="utf-8") as file:
            file.write(config)
        try:
            subprocess.run([sys.executable, str(GAME.parent / "eng/protected_run.py"),
                            "--clean", "--userdata", str(userdata), "--timeout", "270",
                            engine, "--path", str(GAME), "--windowed", "--resolution",
                            "1152x648", "--max-fps", "30", "res://scenes/act1_demo.tscn"],
                           cwd=GAME.parent, env=env, check=True)
        finally:
            if override.is_file() and override.read_text(encoding="utf-8") == config:
                override.unlink()
    missing = [p.name for p in outputs if not p.is_file() or
               not p.stat().st_size or p.stat().st_mtime_ns == previous[p]]
    if missing:
        raise SystemExit("Landmarks not rebuilt: " + ", ".join(missing))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: prepare_winter.py /absolute/path/to/Godot")
    prepare(str(Path(sys.argv[1]).resolve(strict=True)))
