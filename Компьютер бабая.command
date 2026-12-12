#!/bin/sh
set -eu
cd "$(dirname "$0")"
export DOTNET_ROOT="$PWD/.tools/dotnet" DOTNET_CLI_HOME="$PWD/.tools/dotnet-home" NUGET_PACKAGES="$PWD/.tools/nuget"
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build game/Urman.Game.csproj --no-restore --disable-build-servers -m:1 -v:q
exec python3 eng/protected_run.py --clean --acceptance-profile mansur-room -- "$PWD/.tools/godot/Godot_mono.app/Contents/MacOS/Godot" --path game --windowed --resolution 1280x720 res://scenes/ui/mansur_room.tscn -- "$@"
