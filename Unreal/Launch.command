#!/bin/bash
set -eu
cd "$(dirname "$0")"
engine="${UE_ROOT:-}"
if [[ -z "$engine" ]]; then
  for candidate in /Users/Shared/Epic*/UE_5.9 /Users/Shared/Epic*/UE_5.*; do
    if [[ -x "$candidate/Engine/Build/BatchFiles/Mac/Build.sh" ]]; then
      engine="$candidate"
      break
    fi
  done
fi
if [[ ! -x "$engine/Engine/Build/BatchFiles/Mac/Build.sh" ]]; then
  echo 'Установи Unreal Engine 5.9 через Epic Games Launcher или задай UE_ROOT.'
  exit 1
fi
editor="$engine/Engine/Binaries/Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor"
project="$PWD/UrmanDusk.uproject"
"$engine/Engine/Build/BatchFiles/Mac/Build.sh" UrmanDuskEditor Mac Development -Project="$project" -WaitMutex -NoPCH -MaxParallelActions=3
has_assets() {
  local asset
  for asset in House Pine Grass Phlox Shrub M_Summer M_Garden M_House M_Pine M_Surface M_Glow M_Water M_Veil M_Siding Steep Low Lantern Sounds/KireBir Sounds/KitchenTV M_Bend M_Timber M_Sky; do
    [[ -s "Content/Dusk/$asset.uasset" ]] || return 1
  done
  [[ $(find Content/Dusk/Sounds -name '*.uasset' | wc -l) -ge 32 ]]
}
cache="-DDC=(ZenLocal(ReadOnly=true),Local(Path=$PWD/DerivedDataCache/Local))"
if ! has_assets; then
  python3 prepare_mesh.py
  python3 prepare_garden.py
  python3 prepare_sound.py
  cp ../game/scenes/valley/dusk_{earth,living,wood}.png Staging/
fi
if ! has_assets || [[ Content/Python/init_unreal.py -nt Content/Dusk/M_Timber.uasset && Content/Python/init_unreal.py -nt Saved/InstancedMaterials.ok ]]; then
  "$editor" "$project" "$cache" -run=pythonscript -script="import unreal; unreal.log('Urman import finished')" -AllowCommandletRendering -unattended -nosound
  has_assets || { echo "Не все ассеты импортированы. Проверь LogPython в журнале Unreal."; exit 1; }
  touch Saved/InstancedMaterials.ok
fi
if [[ "${1:-}" == --editor ]]; then
  shift
  exec "$editor" "$project" "$@"
fi
exec "$editor" "$project" "$cache" -game -fullscreen -ResX=1280 -ResY=800 "-ExecCmds=r.DynamicGlobalIlluminationMethod 0,r.ReflectionMethod 2,r.Shadow.Virtual.Enable 0,r.Shadow.MaxResolution 512,r.Shadow.MaxCSMResolution 1024,r.Shadow.CSM.MaxCascades 2,r.VolumetricFog.GridPixelSize 16,r.VolumetricFog.GridSizeZ 48,r.ScreenPercentage 72,r.AntiAliasingMethod 2,r.MotionBlurQuality 0,t.MaxFPS 45" "$@"
