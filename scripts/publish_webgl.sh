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


# --- head injection ---------------------------------------------------------
python3 - "$DST/index.html" <<'PY'
import hashlib, pathlib, re, sys
p = pathlib.Path(sys.argv[1]); t = p.read_text()
build = p.parent / "Build"

# Title only. NOT the loader's productName -- that would move persistentDataPath.
t = re.sub(r'<title>[^<]*</title>', '<title>Armory &amp; Machine</title>', t, count=1)

# Desktop canvas: track the window size instead of Unity's fixed 960x600
# (phones already fill via the template's .unity-mobile path). The game renders
# any aspect since the matchWidthOrHeight fix, and the loader's default
# matchWebGLToCanvasSize follows the DOM size, so this is bigger AND sharper.
# Requested by the maintainer: windowed play was too small to read the numbers.
#
# Deliberately SMALLER than the viewport (92%), with display:block: a first
# attempt at 100vw/100vh overflowed the window on both hosts -- the canvas is
# inline (baseline gap under it) and the centered container has a 38px footer
# (the fullscreen button, which must stay visible), so full-viewport sizing
# spawned scrollbars. 92% leaves margin for both.
t = t.replace('canvas.style.width = "960px";',
              'canvas.style.display = "block"; canvas.style.width = "92vw";')
t = t.replace('canvas.style.height = "600px";',
              'canvas.style.height = "calc(92vh - 38px)";')

# Cache-bust the heavy Build files with a PER-FILE content hash. The gateway
# serves any `?v=`-stamped asset `immutable` (static_files.serve_static), so the
# ~19 MB of wasm+data stops re-downloading on every open: an unchanged file keeps
# its URL and is served from cache, and only a file that actually changed since
# the last build gets a new URL and is re-fetched. index.html itself stays
# `no-store`, so it always carries the current hashes. Immune to CF stuck-cache
# by construction -- a changed file is a different URL. Loader builds each URL as
# `buildUrl + "/<name>"`, so we stamp the string literal.
for name in ("webgl.loader.js", "webgl.data.unityweb",
             "webgl.framework.js.unityweb", "webgl.wasm.unityweb"):
    f = build / name
    if not f.is_file():
        continue
    ver = hashlib.sha256(f.read_bytes()).hexdigest()[:12]
    lit = f'"/{name}"'
    stamped = f'"/{name}?v={ver}"'
    if lit in t:
        t = t.replace(lit, stamped, 1)
    print(f"  versioned {name} -> ?v={ver}")

# Favicon + theme only. NO manifest link and NO apple-mobile-* meta here: the
# dojo's installable-apps feature (/admin/apps) mints this app its own subdomain
# and injects a generated manifest before </head>. Ours would land EARLIER in the
# document and win -- browsers honor the first <link rel="manifest"> -- pointing
# the installed app at scope /armory/ on the wrong origin.
head = '''
    <link rel="icon" type="image/png" sizes="512x512" href="icons/icon-512.png">
    <meta name="theme-color" content="#000000">
'''
if 'icons/icon-512.png' not in t:
    t = t.replace('</head>', head + '  </head>', 1)

p.write_text(t)
print("  index.html: title + manifest/icon tags injected")
PY

echo "published -> $DST"
du -sh "$DST" | sed 's/^/  /'
echo "  icons: $(ls "$DST/icons" | tr '\n' ' ')"
grep -o '<title>[^<]*</title>' "$DST/index.html" | sed 's/^/  /'
