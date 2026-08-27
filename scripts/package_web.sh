#!/usr/bin/env bash
# Zip the published web build as a release asset, so people can self-host or
# archive the game without running the whole Unity pipeline.
#
# Output: dist/web/armory-machine-webgl-<hash>.zip
# <hash> is the webgl.wasm content hash stamped into dist/webgl/index.html by
# publish_webgl.sh, so the asset traces to the exact web release it mirrors.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WEBGL="$ROOT/dist/webgl"
OUT="$ROOT/dist/web"

[[ -f $WEBGL/index.html ]] || { echo "no build at $WEBGL -- run scripts/publish_webgl.sh"; exit 1; }
command -v zip >/dev/null || { echo "need the 'zip' command"; exit 1; }

HASH=$(grep -o 'webgl\.wasm\.unityweb?v=[a-f0-9]*' "$WEBGL/index.html" | head -1 | cut -d= -f2)
[[ -n $HASH ]] || { echo "no version stamp in index.html -- run publish_webgl.sh"; exit 1; }
DATE=$(date +%Y-%m-%d)

STAGE="$OUT/stage/armory-machine-webgl-$HASH"
rm -rf "$OUT/stage"
mkdir -p "$STAGE"
cp -a "$WEBGL/." "$STAGE/"

cat > "$STAGE/README.txt" <<EOF
Armory & Machine -- web build $HASH ($DATE)

The game, built for the browser. Play it online at
https://armory-machine.whipple.ninja -- this zip is the same build, for
self-hosting or archiving.

TO RUN IT
  Serve this folder over HTTP and open index.html. It will NOT work by
  double-clicking index.html: Unity's loader fetches its data files, and
  browsers forbid that on file:// URLs.

  Any static server works, e.g. from inside this folder:
    python3 -m http.server 8080     ->  http://localhost:8080

  For the smallest download over the network, configure your server to send
  the Build/*.unityweb files with "Content-Encoding: br". They are Brotli
  compressed; browsers accept them either way, this just avoids double work.

SAVES
  Your save lives in the browser, scoped to the origin you play on -- so a
  local copy and the website keep separate saves. The in-game Settings page
  has save-file DOWNLOAD / UPLOAD rows to move progress between them.

  Want an offline copy with no web server at all? The Windows build on the
  releases page is this same game wrapped in its own window.

LEGAL
  Armory & Machine is (c) Uken Games / Daybreak Industries, published free
  with their permission. Please don't sell it or claim it as your own.
EOF

mkdir -p "$OUT"
ZIP="$OUT/armory-machine-webgl-$HASH.zip"
rm -f "$ZIP"
( cd "$OUT/stage" && zip -qr "$ZIP" "armory-machine-webgl-$HASH" )
rm -rf "$OUT/stage"

echo "==> $ZIP ($(du -h "$ZIP" | cut -f1))"
