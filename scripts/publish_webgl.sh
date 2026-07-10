#!/usr/bin/env bash
# Copy the WebGL build out of the scratch working copy into dist/, which is what
# the gateway serves. unity-work/ is disposable (unity_import.sh --fresh wipes
# it); dist/ is the stable mount root.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$ROOT/unity-work/build/webgl"
DST="$ROOT/dist/webgl"

[[ -d $SRC ]] || { echo "no build at $SRC -- run scripts/unity_build_webgl.sh"; exit 1; }
[[ -f $SRC/index.html ]] || { echo "$SRC has no index.html"; exit 1; }

mkdir -p "$(dirname "$DST")"
rm -rf "$DST"
cp -a "$SRC" "$DST"

echo "published -> $DST"
du -sh "$DST" | sed 's/^/  /'
find "$DST/Build" -type f -printf '  %-34P %s bytes\n' | sort
