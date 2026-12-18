#!/bin/sh
cd "$(dirname "$0")" || exit 1
export URMAN_SEASON=summer URMAN_LIGHT=night
exec /bin/sh eng/run-act1-demo.sh --fullscreen --max-fps 60 "$@"
