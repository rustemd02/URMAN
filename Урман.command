#!/bin/sh
cd "$(dirname "$0")" || exit 1
export URMAN_SEASON=winter URMAN_LIGHT=night URMAN_COMPACT_RENDER=1
exec /bin/sh eng/run-act1-demo.sh --rendering-method mobile --fullscreen --max-fps 60 "$@"
