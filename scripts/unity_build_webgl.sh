#!/usr/bin/env bash
# Build the imported project to WebGL, headlessly.
# Run scripts/unity_import.sh first and get it compiling clean.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
UNITY="$HOME/Unity/Hub/Editor/6000.0.79f1/Editor/Unity"
WORK="$ROOT/unity-work"
LOG="$ROOT/notes/unity-build.log"

[[ -x $UNITY ]] || { echo "Unity not installed"; exit 1; }
[[ -d $WORK  ]] || { echo "No working copy -- run ./scripts/unity_import.sh"; exit 1; }

mkdir -p "$WORK/Assets/Editor"
cp "$ROOT/scripts/CIBuild.cs" "$WORK/Assets/Editor/CIBuild.cs"

echo "==> building WebGL (UNITY_BUILD_DEV=${UNITY_BUILD_DEV:-0})"
xvfb-run -a "$UNITY" \
  -batchmode -nographics -quit \
  -projectPath "$WORK" \
  -executeMethod CIBuild.WebGL \
  -logFile "$LOG"
rc=$?

echo "==> unity exit=$rc   log: $LOG"
grep -E '^\[CIBuild\]' "$LOG" 2>/dev/null | sed 's/^/  /'
echo
OUT="$WORK/build/webgl"; [[ ${UNITY_BUILD_DEV:-0} == 1 ]] && OUT="$WORK/build/webgl-dev"
# Only trust the artifact if THIS run succeeded -- a stale dir from a previous
# build otherwise reads as success.
if [[ $rc -eq 0 && -d $OUT ]]; then
  echo "===== artifact ====="
   du -sh "$OUT" | sed 's/^/  total: /'
  find "$WORK/build/webgl/Build" -type f -printf '  %-42f %8.1f MB\n' \
    -exec sh -c 'stat -c%s "$1"' _ {} \; 2>/dev/null | paste - - 2>/dev/null | head
  du -sh "$WORK"/build/webgl/Build/* 2>/dev/null | sed 's/^/  /'
else
  echo "no artifact; compile errors:"
  grep -E '^\S+\.cs\([0-9]+,[0-9]+\): error' "$LOG" 2>/dev/null | sort -u | head -25
fi
exit $rc
