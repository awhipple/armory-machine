#!/usr/bin/env bash
# Reconstruct the Armory & Machine source + assets from the archived APK.
#
# Nothing this produces is checked in — see .gitignore. Run this to get a
# working tree; run it again after `rm -rf` to get an identical one.
#
# Requires: dotnet-sdk-8.0, unzip, curl, python3
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

APK="apk/com.uken.armory_1.2_vc21.apk"
APK_SHA="434bf3c06550bfcf7a2d6ad97d8336db5c60822e13381bfa9cb73189852e5f61"
IA_URL="https://archive.org/download/apk_com.uken.armory/apk_com.uken.armory_21_1.2_8da29b27/apk_com.uken.armory_21_1.2_8da29b27.apk"
ASSETRIPPER_VER="1.3.14"
ILSPY_VER="9.1.0.7988"   # 8.x targets net6; 9.x targets net8

step() { printf '\n\033[1m==> %s\033[0m\n' "$1"; }

step "Fetching APK from the Internet Archive"
mkdir -p apk
if [[ ! -f $APK ]]; then curl -fSL --progress-bar -o "$APK" "$IA_URL"; fi
echo "$APK_SHA  $APK" | sha256sum -c -

step "Extracting managed assemblies"
mkdir -p extracted
unzip -o -q -j "$APK" 'assets/bin/Data/Managed/*' -d extracted/

step "Decompiling Assembly-CSharp.dll -> C#"
export PATH="$PATH:$HOME/.dotnet/tools"
command -v ilspycmd >/dev/null || dotnet tool install -g ilspycmd --version "$ILSPY_VER"
rm -rf decompiled && mkdir -p decompiled
ilspycmd extracted/Assembly-CSharp.dll -r extracted -o decompiled -p

step "Fetching AssetRipper $ASSETRIPPER_VER"
# Release asset name is per-platform. Only linux_x64 is regularly exercised;
# the others follow AssetRipper's naming and are a best guess -- a 404 here
# means the name changed, check the releases page.
case "$(uname -s)-$(uname -m)" in
  Linux-x86_64)   AR_ASSET="AssetRipper_linux_x64.zip"  ;;
  Linux-aarch64)  AR_ASSET="AssetRipper_linux_arm64.zip";;
  Darwin-x86_64)  AR_ASSET="AssetRipper_mac_x64.zip"    ;;
  Darwin-arm64)   AR_ASSET="AssetRipper_mac_arm64.zip"  ;;
  *) echo "unsupported platform $(uname -s)-$(uname -m); download AssetRipper manually into tools/assetripper/"; exit 1 ;;
esac
mkdir -p tools
if [[ ! -x tools/assetripper/AssetRipper.GUI.Free ]]; then
  curl -fSL --progress-bar -o tools/ar.zip \
    "https://github.com/AssetRipper/AssetRipper/releases/download/${ASSETRIPPER_VER}/${AR_ASSET}"
  unzip -oq tools/ar.zip -d tools/assetripper
  chmod +x tools/assetripper/AssetRipper.GUI.Free
fi

step "Exporting Unity project (scenes, ScriptableObjects, sprites, audio)"
PORT=9111
tools/assetripper/AssetRipper.GUI.Free --headless --port "$PORT" --log-path /tmp/assetripper.log &
AR_PID=$!
trap 'kill -9 $AR_PID 2>/dev/null || true' EXIT

for _ in $(seq 1 30); do
  curl -sf -o /dev/null "http://127.0.0.1:$PORT/" && break
  sleep 1
done

curl -sf -o /dev/null -X POST "http://127.0.0.1:$PORT/LoadFile"  --data-urlencode "Path=$ROOT/$APK"
rm -rf unity-project && mkdir -p unity-project
curl -sf -o /dev/null -X POST "http://127.0.0.1:$PORT/Export/UnityProject" --data-urlencode "Path=$ROOT/unity-project"

step "Done"
cat <<EOF
  decompiled/      $(find decompiled -name '*.cs' | wc -l) C# files
  unity-project/   $(find unity-project -name '*.asset' 2>/dev/null | wc -l) ScriptableObjects, \
$(find unity-project -name '*.unity' 2>/dev/null | wc -l) scenes

  NOTE: unity-project/.../Resources/CONSTANTS.asset contains Uken's live
  analytics API keys. Do not publish or commit it.
EOF
