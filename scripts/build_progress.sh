#!/usr/bin/env bash
# Feed ~/.claude/progress/armory-build from the Unity build log so the statusline
# renders a bar. Bee prints "[n/total  elapsed]" and resets its counter per
# stage, so weight the stages: the big il2cpp/emscripten stage (>50 items) is
# the bulk of the wall clock; small stages get folded into the tail.
#
# Exits once the build process is gone (writing 100), so it self-terminates.
# The bar self-cleans; never delete it by hand.
set -uo pipefail

LOG="${1:-$HOME/projects/armory-machine/notes/unity-build.log}"
NAME="${2:-armory-build}"
LABEL="${3:-Unity WebGL build}"
FILE="$HOME/.claude/progress/$NAME"
mkdir -p "$(dirname "$FILE")"

printf '0\n%s\n' "$LABEL" > "$FILE"

while pgrep -f 'Hub/Editor/6000.0.79f1/Editor/[U]nity' >/dev/null 2>&1; do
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
