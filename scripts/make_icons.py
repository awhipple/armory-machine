#!/usr/bin/env python3
"""
Fetch the ORIGINAL Armory & Machine app icon from the Internet Archive and
generate the sizes the web build needs.

The icon is Uken/Daybreak's artwork. Like everything else derived from their
binary it is NOT committed -- it's downloaded at publish time and written into
gitignored directories.

Outputs (all under derived/icon/):
    armory-512.png          the original, untouched
    icon-192.png            PWA (Chrome requires >=192 for installability)
    icon-512.png            PWA
    apple-touch-icon.png    180x180, iOS home screen
    tile.svg                small base64-embedded copy for the dojo index tile
"""
import base64
import io
import pathlib
import sys
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
OUT = ROOT / "derived/icon"
SRC_URL = "https://archive.org/download/apk_com.uken.armory/apk_com.uken.armory_itemimage.png"


def main() -> int:
    from PIL import Image

    OUT.mkdir(parents=True, exist_ok=True)
    original = OUT / "armory-512.png"

    if not original.exists():
        print(f"  fetching {SRC_URL}")
        with urllib.request.urlopen(SRC_URL, timeout=60) as r:
            original.write_bytes(r.read())
    img = Image.open(original).convert("RGBA")
    print(f"  original: {img.size[0]}x{img.size[1]}")

    for name, size in (("icon-512.png", 512), ("icon-192.png", 192),
                       ("apple-touch-icon.png", 180)):
        img.resize((size, size), Image.LANCZOS).save(OUT / name, "PNG", optimize=True)
        print(f"  wrote {name:22s} {size}x{size}")

    # A small raster for the dojo tile. The gateway inlines icons/app/<name>.svg;
    # Lucide glyphs tint via currentColor, a raster can't -- but this icon is
    # full-bleed art (white monogram on black), so it wants to be shown as-is.
    tile = img.resize((128, 128), Image.LANCZOS)
    buf = io.BytesIO()
    tile.save(buf, "PNG", optimize=True)
    b64 = base64.b64encode(buf.getvalue()).decode()
    (OUT / "tile.svg").write_text(
        '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" '
        'viewBox="0 0 128 128" width="24" height="24">'
        f'<image href="data:image/png;base64,{b64}" width="128" height="128"/>'
        "</svg>\n"
    )
    kb = len(b64) / 1024
    print(f"  wrote tile.svg             128x128 embedded ({kb:.0f} KB base64)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
