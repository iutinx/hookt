#!/bin/zsh
# Renders N frames of the main scene to PNGs for visual checks.
# Usage: tools/capture.sh [frames=45] [outdir=/tmp/hookt_cap] [scene]
set -e
GODOT="${GODOT:-$HOME/Downloads/Godot_mono.app/Contents/MacOS/Godot}"
FRAMES="${1:-45}"
OUT="${2:-/tmp/hookt_cap}"
SCENE="${3:-}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
rm -rf "$OUT" && mkdir -p "$OUT"
"$GODOT" --path "$ROOT/game/godot/hookt" $SCENE --resolution 1280x720 \
  --write-movie "$OUT/frame.png" --fixed-fps 30 --quit-after "$FRAMES" 2>&1 \
  | grep -E "ERROR|SCRIPT ERROR|Shader|error" || true
ls "$OUT" | tail -1
