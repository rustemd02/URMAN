#!/bin/sh
set -eu
cd "$(dirname "$0")"
tools="$PWD/.tools"
if [ ! -x "$tools/dotnet/dotnet" ]; then
    tools="$(dirname "$(git rev-parse --path-format=absolute --git-common-dir)")/.tools"
fi
godot="$tools/godot/Godot_mono.app/Contents/MacOS/Godot"
if [ ! -x "$godot" ] || [ ! -x "$tools/dotnet/dotnet" ]; then
    echo "Для запуска нужны Godot Mono и .NET из .tools основного проекта."
    exit 1
fi
export DOTNET_ROOT="$tools/dotnet" DOTNET_CLI_HOME="$tools/dotnet-home" NUGET_PACKAGES="$tools/nuget"
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
# Keep the preview's checkpoints and display settings separate from the main game.
export HOME="$HOME/Library/Application Support/URMAN-Prologue"
mkdir -p "$HOME"
dll=game/.godot/mono/temp/bin/Debug/Urman.Game.dll
if [ ! -f "$dll" ] || [ -n "$(find game/scripts -name '*.cs' -newer "$dll" -print -quit)" ]; then
    dotnet build game/Urman.Game.csproj -nologo -v:q -p:NuGetAudit=false
fi
if [ ! -f game/assets/generated/urman_character_kit.glb.import ] || [ ! -d game/.godot/imported ]; then
    echo "Откройте game/project.godot в Godot Mono и дождитесь импорта ресурсов."
    exit 1
fi
export URMAN_START=newgame
exec "$godot" --path game --windowed --resolution 1280x720
