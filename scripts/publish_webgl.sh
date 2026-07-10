#!/usr/bin/env bash
# Copy the WebGL build out of the scratch working copy into dist/, which is what
# the gateway serves, then dress it up as an installable app:
#
#   * the ORIGINAL Armory & Machine icon (fetched from the Internet Archive)
#   * a manifest scoped to /armory/ so "Add to Home screen" installs it with the
#     right name and icon
#   * apple-touch-icon + meta tags so iOS does the same
#
# ⚠ The manifest deliberately stays on the DOJO ORIGIN (start_url /armory/).
#   IndexedDB is origin-scoped: installing this as armory.whipple.ninja would be
#   a different origin with a different save file.
#
# ⚠ We rewrite only <title>. Unity derives the WebGL persistentDataPath from
#   companyName + productName, so changing productName would move the save.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$ROOT/unity-work/build/webgl"
DST="$ROOT/dist/webgl"
ICONS="$ROOT/derived/icon"

[[ -d $SRC ]] || { echo "no build at $SRC -- run scripts/unity_build_webgl.sh"; exit 1; }
[[ -f $SRC/index.html ]] || { echo "$SRC has no index.html"; exit 1; }

mkdir -p "$(dirname "$DST")"
rm -rf "$DST"
cp -a "$SRC" "$DST"

# --- icons -----------------------------------------------------------------
python3 "$ROOT/scripts/make_icons.py" >/dev/null
mkdir -p "$DST/icons"
cp "$ICONS/icon-192.png" "$ICONS/icon-512.png" "$ICONS/apple-touch-icon.png" "$DST/icons/"

cat > "$DST/manifest.webmanifest" <<'JSON'
{
  "id": "/armory/",
  "name": "Armory & Machine",
  "short_name": "Armory & Machine",
  "description": "A machine sits alone in the darkness. It is warm.",
  "start_url": "/armory/",
  "scope": "/armory/",
  "display": "standalone",
  "orientation": "portrait",
  "background_color": "#000000",
  "theme_color": "#000000",
  "icons": [
    { "src": "icons/icon-192.png", "sizes": "192x192", "type": "image/png", "purpose": "any" },
    { "src": "icons/icon-512.png", "sizes": "512x512", "type": "image/png", "purpose": "any" }
  ]
}
JSON

# --- head injection ---------------------------------------------------------
python3 - "$DST/index.html" <<'PY'
import pathlib, re, sys
p = pathlib.Path(sys.argv[1]); t = p.read_text()

# Title only. NOT the loader's productName -- that would move persistentDataPath.
t = re.sub(r'<title>[^<]*</title>', '<title>Armory &amp; Machine</title>', t, count=1)

head = '''
    <link rel="manifest" href="manifest.webmanifest">
    <link rel="icon" type="image/png" sizes="512x512" href="icons/icon-512.png">
    <link rel="apple-touch-icon" href="icons/apple-touch-icon.png">
    <meta name="apple-mobile-web-app-capable" content="yes">
    <meta name="apple-mobile-web-app-status-bar-style" content="black">
    <meta name="apple-mobile-web-app-title" content="Armory &amp; Machine">
    <meta name="theme-color" content="#000000">
'''
if 'manifest.webmanifest' not in t:
    t = t.replace('</head>', head + '  </head>', 1)

p.write_text(t)
print("  index.html: title + manifest/icon tags injected")
PY

echo "published -> $DST"
du -sh "$DST" | sed 's/^/  /'
echo "  icons: $(ls "$DST/icons" | tr '\n' ' ')"
grep -o '<title>[^<]*</title>' "$DST/index.html" | sed 's/^/  /'
