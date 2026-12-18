#!/bin/bash
set -eu
cd "$(dirname "$0")"
engine="${UE_ROOT:-}"
if [[ -z "$engine" ]]; then
  for candidate in /Users/Shared/Epic*/UE_5.6 /Users/Shared/Epic*/UE_5.*; do
    if [[ -x "$candidate/Engine/Build/BatchFiles/Mac/Build.sh" ]]; then
      engine="$candidate"
      break
    fi
  done
fi
if [[ ! -x "$engine/Engine/Build/BatchFiles/Mac/Build.sh" ]]; then
  echo 'Установи Unreal Engine 5.6 через Epic Games Launcher или задай UE_ROOT.'
  exit 1
fi
python3 prepare_mesh.py
python3 prepare_sound.py
cp ../game/assets/textures/painterly/damp_earth_v2_albedo.png Staging/Earth.png
"$engine/Engine/Build/BatchFiles/Mac/Build.sh" UrmanDuskEditor Mac Development -Project="$PWD/UrmanDusk.uproject" -WaitMutex
exec "$engine/Engine/Binaries/Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor" "$PWD/UrmanDusk.uproject"
