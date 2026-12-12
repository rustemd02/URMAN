"""Incremental preparation for a protected Mac source-tree launch."""

import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
GODOT = ROOT / ".tools/godot/Godot_mono.app/Contents/MacOS/Godot"
DOTNET = ROOT / ".tools/dotnet/dotnet"
CACHE = ROOT / "game/.godot/local-launch.json"
BIN = ROOT / "game/.godot/mono/temp/bin/Debug"
BUILD_FILES = (".cs", ".csproj", ".props", ".targets", ".editorconfig", ".resx")


def stamp(paths):
    """Include renames, deletions and replacements, even with preserved mtimes."""
    digest = hashlib.sha256()
    for path in sorted(paths):
        try:
            st = os.stat(path)
        except FileNotFoundError:
            return None
        digest.update(repr((str(path), st.st_size, st.st_mtime_ns, st.st_ctime_ns)).encode())
    return digest.hexdigest()


def files(directory):
    for base, dirs, names in os.walk(directory, onerror=raise_error):
        dirs[:] = [d for d in dirs if d not in (".godot", ".git", "bin", "obj", "__pycache__")]
        for name in names:
            if name != ".DS_Store":
                yield os.path.join(base, name)


def raise_error(error):
    raise error


def snapshot():
    game = list(files("game"))
    code = [p for p in game if p.endswith(BUILD_FILES)]
    common = list(files("src-dotnet")) + [str(p) for pattern in
        ("Directory.*", "NuGet.*", "global.json") for p in ROOT.glob(pattern)]
    common += [str(DOTNET), str(Path(__file__).resolve()), "eng/dotnet-env.sh"]
    packs = ["game/content/urman." + c + ".compiled.v1.json" for c in ("chapter1", "fullgame")]
    codes = [str(p) for p in BIN.glob("*") if p.is_file()]
    # The import bootstrap can temporarily rewrite project.godot with identical
    # final bytes. Its contents determine freshness, not its timestamp.
    # Godot reads shader text directly. A new path needs an editor scan for
    # its UID, but editing an existing shader needs no import of the models.
    shaders = sorted(p for p in game if p.endswith((".gdshader", ".gdshaderinc")))
    direct = set(shaders)
    assets = [p for p in game if not p.endswith(BUILD_FILES + (".uid", ".import"))
              and p != "game/project.godot" and p not in packs and p not in direct
              and not p.startswith("game/assets/images/")]
    images = [p for p in game if p.startswith("game/assets/images/") and not p.endswith(".import")]
    imported = list(files("game/.godot/imported")) if Path("game/.godot/imported").is_dir() else []
    return {
        "shaders": stamp(shaders),
        "packs": [stamp(common + list(files("content")) + list(files("tools-dotnet/Urman.ContentCli"))
                        + ["eng/compile-game-content.sh", "eng/package-document-images.py"]),
                  stamp(packs + images)],
        "build": [stamp(common + code), stamp(codes + [str(BIN / "Urman.Game.dll")])],
        "import": [stamp(assets + [str(GODOT), str(Path(sys.argv[0]).resolve())]),
                   hashlib.sha256(Path("game/project.godot").read_bytes() + repr(shaders).encode()).hexdigest(),
                   stamp(imported + ["game/.godot/uid_cache.bin"] +
                         [p for p in game if p.endswith((".import", ".uid"))]) if imported else None],
    }


def prepare(import_assets):
    if Path.cwd() != ROOT or os.environ.get("URMAN_PROTECTED_RUN") != "1":
        raise RuntimeError("Run via the protected local launcher")
    try:
        previous = json.loads(CACHE.read_text())
    except (FileNotFoundError, ValueError):
        previous = {}
    before = snapshot()

    def changed(step):
        return (not isinstance(previous, dict) or previous.get(step) != before[step]
                or None in before[step] or os.environ.get("URMAN_FORCE_REFRESH") == "1")

    steps = []
    after = before
    if changed("packs"):
        subprocess.run(["/bin/sh", "eng/compile-game-content.sh"], check=True)
        steps.append("packs")
    if changed("build"):
        subprocess.run([str(DOTNET), "build", "game/Urman.Game.csproj", "--no-restore",
                        "--disable-build-servers", "--verbosity", "minimal", "-nodeReuse:false", "-m:1"], check=True)
        steps.append("build")
    if changed("import") or "packs" in steps:
        import_assets()
        steps.append("import")
    if steps:
        after = snapshot()
        # Never bless a concurrent edit or a refresh that failed halfway.
        for key in ("packs", "build"):
            if before[key][0] != after[key][0] or None in after[key]:
                raise RuntimeError(f"Local {key} inputs changed or outputs missing. Run again.")
        if None in after["import"]:
            raise RuntimeError("Godot asset import is incomplete")
        if before["import"][:2] != after["import"][:2]:
            raise RuntimeError("Assets changed while preparing the game. Run again.")
        with tempfile.NamedTemporaryFile("w", dir=CACHE.parent, delete=False) as f:
            json.dump(after, f)
        os.replace(f.name, CACHE)
    # Only the protected source-tree launcher can vouch for the complete
    # asset set. An editor run or a packaged build never adopts this cache.
    if os.environ.get("URMAN_FORCE_REFRESH") != "1":
        os.environ["URMAN_STREET_REVISION"] = hashlib.sha256(
            json.dumps(after, sort_keys=True).encode()).hexdigest()
    print("local-launch: " + (", ".join(steps) if steps else "up to date"), flush=True)


if __name__ == "__main__":
    prepare(lambda: subprocess.run([str(GODOT), "--headless", "--path", "game", "--import"], check=True))
    if sys.argv[1:2] == ["--play"]:
        from local_metal import run
        sys.exit(run(sys.argv[2:]))
