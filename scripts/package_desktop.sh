#!/usr/bin/env bash
# Package the released WebGL artifact (dist/webgl) as an offline Windows
# desktop app: prebuilt Electron win64 runtime + the shell in
# scripts/electron/, exe stamped (icon + version) via resedit — no wine.
#
#   ./scripts/package_desktop.sh --test   # recommended: headless boot check
#                                         # (xvfb + linux electron) first
#   ./scripts/package_desktop.sh          # package only
#
# Output: dist/desktop/ArmoryAndMachine-windows-x64-<hash>.zip
# <hash> is the webgl.wasm content hash stamped into dist/webgl/index.html,
# so the zip is traceable to the exact public release it wraps.
#
# Publishing the zip (GitHub Release on the public pages repo) is a separate,
# the maintainer-approved step — same rule as publish.sh --public.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$ROOT/scripts/electron"
WEBGL="$ROOT/dist/webgl"
OUT="$ROOT/dist/desktop"
STAGE="$OUT/stage"
EVER="43.4.0"   # keep in sync with scripts/electron/package.json
CACHE="$ROOT/tools/electron-cache"

[[ -f "$WEBGL/index.html" ]] || { echo "no dist/webgl — run unity_build_webgl.sh + publish.sh first" >&2; exit 1; }
HASH=$(grep -o 'webgl\.wasm\.unityweb?v=[a-f0-9]*' "$WEBGL/index.html" | head -1 | cut -d= -f2)
DATE=$(date +%Y-%m-%d)
echo "==> desktop package: webgl build $HASH"

( cd "$SRC" && npm install --no-audit --no-fund --loglevel=error )

mkdir -p "$STAGE"
python3 - "$WEBGL/icons/icon-512.png" "$STAGE/icon.ico" "$STAGE/icon.png" <<'PY'
import sys
from PIL import Image
img = Image.open(sys.argv[1]).convert('RGBA')
img.save(sys.argv[2], sizes=[(256,256),(128,128),(64,64),(48,48),(32,32),(16,16)])
img.resize((256,256), Image.LANCZOS).save(sys.argv[3])
PY

# App payload — identical for the smoke test and the shipped exe.
APP="$STAGE/app"
rm -rf "$APP"; mkdir -p "$APP"
cp "$SRC/main.cjs" "$APP/main.cjs"
cp "$SRC/app-package.json" "$APP/package.json"
cp "$STAGE/icon.png" "$APP/icon.png"
cp -r "$WEBGL" "$APP/webgl"

if [[ "${1:-}" == "--test" ]]; then
  echo "==> smoke test (xvfb + linux electron, software WebGL)"
  rm -rf "$OUT/test"
  ELECTRON_DISABLE_SANDBOX=1 xvfb-run -a \
    "$SRC/node_modules/.bin/electron" --no-sandbox "$APP" --shell-test="$OUT/test" \
    || { echo "SMOKE TEST FAILED — see $OUT/test/console.txt" >&2; exit 1; }
  echo "    boot marker seen; screenshot: $OUT/test/screenshot.png"
fi

WZIP="$CACHE/electron-v$EVER-win32-x64.zip"
if [[ ! -f "$WZIP" ]]; then
  mkdir -p "$CACHE"
  echo "==> downloading electron v$EVER win32-x64 runtime"
  curl -fL --retry 3 -o "$WZIP.part" \
    "https://github.com/electron/electron/releases/download/v$EVER/electron-v$EVER-win32-x64.zip"
  mv "$WZIP.part" "$WZIP"
fi

DIRNAME="Armory & Machine"
WIN="$STAGE/win/$DIRNAME"
rm -rf "$STAGE/win"; mkdir -p "$WIN"
unzip -q "$WZIP" -d "$WIN"
rm -f "$WIN/resources/default_app.asar"
cp -r "$APP" "$WIN/resources/app"
mv "$WIN/electron.exe" "$WIN/Armory & Machine.exe"
node "$SRC/stamp_exe.mjs" "$WIN/Armory & Machine.exe" "$STAGE/icon.ico" "$HASH"
sed -e "s/__BUILD_HASH__/$HASH/" -e "s/__BUILD_DATE__/$DATE/" \
  "$SRC/README-dist.txt" > "$WIN/README.txt"

ZIP="$OUT/ArmoryAndMachine-windows-x64-$HASH.zip"
rm -f "$ZIP"
( cd "$STAGE/win" && zip -qr "$ZIP" "$DIRNAME" )
echo "==> $ZIP ($(du -h "$ZIP" | cut -f1))"
