#!/usr/bin/env bash
# Write a 0-100 progress file from the Unity build log, for anything on your
# machine that renders one (a shell statusline, a widget). Set PROGRESS_DIR in
# .env to enable it; it is inert otherwise. Bee prints "[n/total  elapsed]" and
# resets its counter per stage, so weight the stages: the big il2cpp/emscripten
# stage (>50 items) is the bulk of the wall clock; small stages fold into the
# tail.
#
# Exits once the build process is gone (writing 100), so it self-terminates.
# The bar self-cleans; never delete it by hand.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$ROOT/scripts/lib/env.sh"
. "$ROOT/scripts/lib/unity.sh"

LOG="${1:-$ROOT/notes/unity-build.log}"
NAME="${2:-armory-build}"
LABEL="${3:-Unity WebGL build}"

[[ -n ${PROGRESS_DIR:-} ]] || { echo "PROGRESS_DIR unset (see .env.example); nothing to feed"; exit 0; }
FILE="$PROGRESS_DIR/$NAME"
mkdir -p "$PROGRESS_DIR"

printf '0\n%s\n' "$LABEL" > "$FILE"

while pgrep -f "Editor/$UNITY_VERSION/.*[U]nity" >/dev/null 2>&1; do
  prog=$(grep -oE '^\[ *[0-9]+/[0-9]+' "$LOG" 2>/dev/null | tail -1 | tr -d '[ ')
  if [[ -n $prog ]]; then
    n=${prog%%/*}; t=${prog##*/}
    if (( t > 50 )); then
      # main compile stage -> map onto 5..95
      pct=$(( 5 + n * 90 / t ))
    else
      pct=96   # short trailing stages (link, postprocess)
    fi
    (( pct > 99 )) && pct=99
    printf '%s\n%s\n' "$pct" "$LABEL" > "$FILE"
  fi
  sleep 3
done

printf '100\n%s\n' "$LABEL" > "$FILE"
