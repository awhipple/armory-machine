#!/usr/bin/env bash
# Ship the current build.
#
#   ./scripts/publish.sh            -> DOJO ONLY (dist/webgl; live immediately).
#   ./scripts/publish.sh --public   -> also commit + push the GitHub Pages
#                                      checkout: THE public release.
#
# Policy (maintainer, 2026-07-14): the GitHub Pages copy is a public release, not a
# mirror. Updates land on the dojo first; the maintainer verifies them there and then
# approves the public push as a separate, deliberate step. Never run --public
# (or push the pages checkout) without that approval.
#
# The pages checkout still receives the SAME artifact -- verify on the dojo,
# then release exactly what was verified.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PAGES="${ARMORY_PAGES_DIR:-$HOME/projects/armory-machine-pages}"

"$ROOT/scripts/publish_webgl.sh"

if [[ "${1:-}" == "--public" ]]; then
  echo
  "$ROOT/scripts/publish_pages.sh"
  echo
  if git -C "$PAGES" status -sb | head -1 | grep -q ahead; then
    git -C "$PAGES" push
    echo "PUBLIC release pushed -- GitHub Pages rebuilds in about a minute"
    echo "release artifacts (GitHub Release assets, need the maintainer's approval to publish):"
    echo "  ./scripts/package_desktop.sh --test   # Windows offline zip"
    echo "  ./scripts/package_web.sh              # self-host / archive zip"
    echo "  then: gh release create build-<hash>  # see notes/PUBLIC_RELEASE.md"
  else
    echo "pages checkout has nothing to push"
  fi
else
  echo
  echo "dojo only. After verifying there, release publicly with:"
  echo "  ./scripts/publish.sh --public"
fi
