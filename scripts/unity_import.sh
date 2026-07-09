#!/usr/bin/env bash
# First contact: open the AssetRipper export in Unity 6 headlessly, let it import
# and compile, and dump whatever it complains about.
#
# This is the spike. We are not trying to make it pretty -- we want the error list.
#
# Usage: ./scripts/unity_import.sh [--fresh]
#   --fresh   discard the working copy and re-copy from unity-project/
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
UNITY="$HOME/Unity/Hub/Editor/6000.0.79f1/Editor/Unity"
SRC="$ROOT/unity-project/ExportedProject"
WORK="$ROOT/unity-work"
LOG="$ROOT/notes/unity-import.log"

[[ -x $UNITY ]] || { echo "Unity not installed at $UNITY"; exit 1; }
[[ -d $SRC   ]] || { echo "No export at $SRC -- run ./rebuild.sh"; exit 1; }

if [[ ${1:-} == --fresh || ! -d $WORK ]]; then
  echo "==> fresh working copy: $WORK"
  rm -rf "$WORK"; cp -a "$SRC" "$WORK"
fi

echo "==> patching removed-API calls"
"$ROOT/scripts/patch_project.sh"

echo "==> importing (this can take several minutes on first run)"
# -quit makes Unity exit once the import + compile settles.
xvfb-run -a "$UNITY" \
  -batchmode -nographics -quit \
  -projectPath "$WORK" \
  -logFile "$LOG" \
  -accept-apiupdate
rc=$?

echo "==> unity exit=$rc   log: $LOG"
echo
echo "===== compile errors ====="
grep -E '^\S+\.cs\([0-9]+,[0-9]+\): error' "$LOG" 2>/dev/null | sort | uniq | head -40
n=$(grep -cE '^\S+\.cs\([0-9]+,[0-9]+\): error' "$LOG" 2>/dev/null || echo 0)
echo "----- $n total compile errors -----"
echo
echo "===== other failures ====="
grep -iE 'Assertion|Exception|Fatal|Aborting|failed to' "$LOG" 2>/dev/null | grep -viE 'dbus' | head -10
exit $rc
