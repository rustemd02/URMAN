"""Reuse Godot's Metal shader binaries across temporary local play sessions."""

import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
GODOT = ROOT / ".tools/godot/Godot_mono.app/Contents/MacOS/Godot"
LOCAL = ROOT / "game/.godot/local-metal"
SESSION = Path.home() / "Library/Application Support/Godot/app_userdata/URMAN/shader_cache"
# Godot keys include the backend, shader source and variant. Never copy a
# user profile, settings, log or save, and never follow a link out of a cache.
KEY = re.compile(r"[A-Za-z0-9_]+/[0-9a-f]{64}/[0-9a-f]{40}\.metal\.cache")


def transfer(source, destination):
    if not source.is_dir() or source.is_symlink() or destination.is_symlink():
        return 0
    count = 0
    for path in source.glob("*/*/*.metal.cache"):
        key = path.relative_to(source)
        if not KEY.fullmatch(key.as_posix()) or not path.is_file():
            continue
        target = destination / key
        if target.exists() or any(p.is_symlink() for p in (path, path.parent, path.parent.parent,
                                                          target, target.parent, target.parent.parent)):
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.NamedTemporaryFile(dir=target.parent, delete=False) as tmp:
            with path.open("rb") as f:
                shutil.copyfileobj(f, tmp)
        os.replace(tmp.name, target)
        count += 1
    return count


def sync(source, destination):
    try:
        return transfer(source, destination)
    except OSError as error:
        print(f"local-metal: cache unavailable ({error.strerror})", file=sys.stderr)
        return 0


def run(args):
    if os.environ.get("URMAN_PROTECTED_RUN") != "1":
        raise RuntimeError("Run via eng/protected_run.py")
    use_cache = sys.platform == "darwin" and os.environ.get("URMAN_FORCE_REFRESH") != "1"
    if use_cache:
        print(f"local-metal: restored {sync(LOCAL, SESSION)} shaders", flush=True)
    status = subprocess.call([str(GODOT), "--path", "game", *args], cwd=ROOT)
    if status == 0 and use_cache:
        print(f"local-metal: cached {sync(SESSION, LOCAL)} new shaders", flush=True)
    return status


if __name__ == "__main__":
    sys.exit(run(sys.argv[1:]))
