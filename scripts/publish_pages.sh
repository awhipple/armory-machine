#!/usr/bin/env bash
# Publish dist/webgl to the PUBLIC GitHub Pages checkout, which serves
# https://armory-machine.whipple.ninja (Pages: branch main, root; the CNAME
# file below is what binds the custom domain).
#
# The dual-mode invariant: the public copy is the SAME artifact the dojo
# serves. Run scripts/publish_webgl.sh first, then this -- never let the two
# sides drift. Nothing needs stripping: the build carries no dojo address, and
# the cloud-save / remote-log clients probe their own origin, get a 404 on
# Pages, and hide themselves (the save-file rows appear instead). That property
# is exactly what cloud_save_test.mjs's NO-DOJO run asserts.
#
# The `?v=` content hashes publish_webgl.sh stamps are for the dojo gateway's
# immutable caching; GitHub Pages ignores the query string and serves the file
# normally (default ~10 min caching). Harmless, and keeping them means one
# artifact, not two.
#
# This COMMITS the pages checkout but never pushes. Pushing IS the public
# deploy -- Aaron does that. Setup checklist: notes/PUBLIC_RELEASE.md.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$ROOT/dist/webgl"
PAGES="${ARMORY_PAGES_DIR:-$HOME/projects/armory-machine-pages}"
DOMAIN="armory-machine.whipple.ninja"

[[ -f $SRC/index.html ]] || { echo "no published build at $SRC -- run scripts/publish_webgl.sh first"; exit 1; }
[[ -d $PAGES/.git ]] || { echo "no pages checkout at $PAGES -- see notes/PUBLIC_RELEASE.md"; exit 1; }

rsync -a --delete \
  --exclude .git --exclude CNAME --exclude .nojekyll --exclude README.md \
  "$SRC/" "$PAGES/"

echo "$DOMAIN" > "$PAGES/CNAME"
touch "$PAGES/.nojekyll"   # skip the Jekyll pass; nothing here is a Jekyll site

cd "$PAGES"
git add -A
if git diff --cached --quiet; then
  echo "pages checkout already matches dist/webgl -- nothing to commit"
else
  git commit -q -m "Publish build $(date +%F)"
  echo "committed:"
fi
git log --oneline -1 | sed 's/^/  /'
echo "deploy (public!) with:  git -C $PAGES push"
