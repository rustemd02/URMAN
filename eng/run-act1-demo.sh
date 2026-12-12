#!/bin/sh

set -eu

URMAN_ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
GODOT="$URMAN_ROOT/.tools/godot/Godot_mono.app/Contents/MacOS/Godot"

[ -x "$GODOT" ] || {
  echo "act1-demo: missing Godot .NET binary: $GODOT" >&2
  exit 1
}

cd "$URMAN_ROOT"
. "$URMAN_ROOT/eng/dotnet-env.sh"

# Keep the player's existing saves intact during a local test session.
if [ "${URMAN_PROTECTED_RUN:-0}" != "1" ]; then
  exec python3 "$URMAN_ROOT/eng/protected_run.py" /bin/sh "$URMAN_ROOT/eng/run-act1-demo.sh" "$@"
fi

python3 "$URMAN_ROOT/eng/prepare_local.py"
exec python3 "$URMAN_ROOT/eng/local_metal.py" "$@"
