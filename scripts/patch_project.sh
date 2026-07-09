#!/usr/bin/env bash
# Fixes the decompiled project needs before Unity 6 will compile it.
# Idempotent; run against unity-work/ after a fresh copy.
#
# Unity's own API updater (-accept-apiupdate) handles anything marked
# UnityUpgradable -- e.g. Application.CaptureScreenshot -> ScreenCapture.
# What's left here is the APIs Unity removed with no replacement.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$ROOT/unity-work/Assets/Scripts/Assembly-CSharp"
[[ -d $SRC ]] || { echo "no unity-work; run scripts/unity_import.sh --fresh"; exit 1; }

# UnityEngine.Analytics.SetUserId was removed outright. The calls are pure
# side-effect on a service we're stripping anyway, so drop them.
n=$(grep -c 'Analytics\.SetUserId(' "$SRC/AnalyticsController.cs" || true)
if (( n > 0 )); then
  sed -i '/Analytics\.SetUserId(userInfo\.userId);/d' "$SRC/AnalyticsController.cs"
  echo "  removed $n Analytics.SetUserId() call(s)"
else
  echo "  Analytics.SetUserId already removed"
fi

echo "patch complete"
