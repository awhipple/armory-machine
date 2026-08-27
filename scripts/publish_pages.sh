#!/usr/bin/env bash
# Publish dist/webgl to the PUBLIC GitHub Pages checkout, which serves
# https://armory-machine.whipple.ninja (Pages: branch gh-pages, root; the CNAME
# file below is what binds the custom domain).
#
# One repo, two branches: `main` is this project's source, `gh-pages` is the
# built site. The checkout at $PAGES tracks gh-pages and holds nothing else.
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
# deploy -- the maintainer does that. Setup checklist: notes/PUBLIC_RELEASE.md.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$ROOT/scripts/lib/env.sh"
SRC="$ROOT/dist/webgl"
PAGES="${ARMORY_PAGES_DIR:-}"
DOMAIN="armory-machine.whipple.ninja"

[[ -f $SRC/index.html ]] || { echo "no published build at $SRC -- run scripts/publish_webgl.sh first"; exit 1; }
[[ -n $PAGES ]] || { cat >&2 <<'EOF'
ARMORY_PAGES_DIR is not set -- it must point at a checkout of the gh-pages
branch (the built site). Put it in .env (see .env.example); create one with:

  git worktree add ../armory-machine-pages gh-pages
EOF
exit 1; }
[[ -d $PAGES/.git ]] || { echo "no pages checkout at $PAGES -- see notes/PUBLIC_RELEASE.md"; exit 1; }

rsync -a --delete \
  --exclude .git --exclude CNAME --exclude .nojekyll --exclude README.md \
  --exclude banner.png \
  "$SRC/" "$PAGES/"

echo "$DOMAIN" > "$PAGES/CNAME"
touch "$PAGES/.nojekyll"   # skip the Jekyll pass; nothing here is a Jekyll site

# --- installability (PWA) ----------------------------------------------------
# dist/webgl deliberately ships NO manifest: on the dojo the /admin/apps
# injector adds one, and ours would land earlier in <head> and win (see
# publish_webgl.sh). The public copy is its own origin with no injector, so the
# manifest is added HERE, to the pages checkout only. Everything is
# origin-relative ("./"), so the same tree installs correctly from the custom
# domain or a bare github.io URL. Icons are the original Uken art that
# publish_webgl.sh already put in icons/. The no-op service worker mirrors the
# dojo's installable-apps feature (older Chrome requires one to install).
cat > "$PAGES/manifest.webmanifest" <<'MANIFEST'
{
  "id": "./",
  "name": "Armory & Machine",
  "short_name": "Armory & Machine",
  "start_url": "./",
  "scope": "./",
  "display": "standalone",
  "orientation": "any",
  "background_color": "#000000",
  "theme_color": "#000000",
  "icons": [
    { "src": "icons/icon-192.png", "sizes": "192x192", "type": "image/png", "purpose": "any" },
    { "src": "icons/icon-512.png", "sizes": "512x512", "type": "image/png", "purpose": "any" },
    { "src": "icons/icon-512.png", "sizes": "512x512", "type": "image/png", "purpose": "maskable" }
  ]
}
MANIFEST

cat > "$PAGES/sw.js" <<'SW'
// Deliberately empty: exists only so the page can register a service worker,
// which some Chrome versions require before offering "Install app".
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', () => self.clients.claim());
SW

python3 - "$PAGES/index.html" <<'PY'
import pathlib, sys
p = pathlib.Path(sys.argv[1]); t = p.read_text()
head = (
    '\n    <link rel="manifest" href="manifest.webmanifest">'
    '\n    <meta name="mobile-web-app-capable" content="yes">'
    '\n    <meta name="apple-mobile-web-app-capable" content="yes">'
    '\n    <meta name="apple-mobile-web-app-title" content="Armory &amp; Machine">'
    '\n    <link rel="apple-touch-icon" href="icons/apple-touch-icon.png">'
    "\n    <script>if('serviceWorker'in navigator){navigator.serviceWorker.register('./sw.js').catch(()=>{})}</script>"
    '\n  ')
if 'manifest.webmanifest' not in t:
    t = t.replace('</head>', head + '</head>', 1)
    p.write_text(t)
    print("  index.html: manifest + install tags injected (pages copy only)")
else:
    print("  index.html: manifest tags already present")
PY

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
