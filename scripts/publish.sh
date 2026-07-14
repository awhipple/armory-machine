#!/usr/bin/env bash
# Ship the current build to BOTH hosts in one step:
#
#   1. publish_webgl.sh   -> dist/webgl          (the dojo serves this live)
#   2. publish_pages.sh   -> pages checkout      (commit)
#   3. git push the pages checkout               (THE public deploy;
#                                                 GitHub Pages rebuilds in ~1 min)
#
# Use --no-push to stop after the commit (e.g. verify on the dojo first, then
# `git -C ~/projects/armory-machine-pages push` when satisfied). Everything is
# idempotent; re-running publishes whatever unity-work/build/webgl holds.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PAGES="${ARMORY_PAGES_DIR:-$HOME/projects/armory-machine-pages}"
PUSH=1
[[ "${1:-}" == "--no-push" ]] && PUSH=0

"$ROOT/scripts/publish_webgl.sh"
echo
"$ROOT/scripts/publish_pages.sh"

if [[ $PUSH -eq 1 ]]; then
  echo
  if git -C "$PAGES" status -sb | head -1 | grep -q ahead; then
    git -C "$PAGES" push
    echo "public deploy pushed -- GitHub Pages rebuilds in about a minute"
  else
    echo "pages checkout has nothing to push"
  fi
else
  echo "skipped push (--no-push). Deploy later with: git -C $PAGES push"
fi
