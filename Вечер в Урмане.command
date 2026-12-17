#!/bin/sh
set -eu
cd "$(dirname "$0")"
export DOTNET_ROOT="$PWD/.tools/dotnet"
godot="$PWD/.tools/godot/Godot_mono.app/Contents/MacOS/Godot"
if [ ! -x "$godot" ]; then godot="$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot"; fi
exec python3 eng/protected_run.py --clean --acceptance-profile dusk-walk -- "$godot" --path game --fullscreen --resolution 3840x2160 res://scenes/valley/dusk.tscn
