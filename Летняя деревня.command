#!/bin/sh
set -eu
cd "$(dirname "$0")"
export DOTNET_ROOT="$PWD/.tools/dotnet"
godot="$PWD/.tools/godot/Godot_mono.app/Contents/MacOS/Godot"
if [ ! -x "$godot" ]; then godot="$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot"; fi
exec python3 eng/protected_run.py --clean --acceptance-profile summer-valley -- "$godot" --path game --windowed --resolution 1440x900 res://scenes/valley/valley.tscn
