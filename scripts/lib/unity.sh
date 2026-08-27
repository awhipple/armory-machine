# Locate the Unity editor and run it headlessly, portably.
# Sourced by scripts/unity_import.sh and scripts/unity_build_webgl.sh.
#
# Overrides:
#   UNITY_BIN      full path to the Unity executable (wins over the search)
#   UNITY_VERSION  editor version to look for (default: the pinned one)
#
# The version is pinned because the patch set in patch_project.sh targets the
# APIs of this editor. Newer 6000.x releases will very likely work; bump at
# your own pace.
. "$(dirname "${BASH_SOURCE[0]}")/env.sh"
UNITY_VERSION="${UNITY_VERSION:-6000.0.79f1}"

find_unity() {
  if [[ -n ${UNITY_BIN:-} ]]; then
    [[ -x $UNITY_BIN ]] || { echo "UNITY_BIN=$UNITY_BIN is not executable" >&2; return 1; }
    printf '%s' "$UNITY_BIN"
    return 0
  fi
  local c
  for c in \
    "$HOME/Unity/Hub/Editor/$UNITY_VERSION/Editor/Unity" \
    "/opt/unity/editors/$UNITY_VERSION/Editor/Unity" \
    "/opt/Unity/Hub/Editor/$UNITY_VERSION/Editor/Unity" \
    "$HOME/Applications/Unity/Hub/Editor/$UNITY_VERSION/Unity.app/Contents/MacOS/Unity" \
    "/Applications/Unity/Hub/Editor/$UNITY_VERSION/Unity.app/Contents/MacOS/Unity"
  do
    [[ -x $c ]] && { printf '%s' "$c"; return 0; }
  done
  echo "Unity $UNITY_VERSION not found." >&2
  echo "Install it through Unity Hub (Installs -> Archive) WITH the WebGL module," >&2
  echo "or point at an existing editor: UNITY_BIN=/path/to/Unity $0" >&2
  return 1
}

# Unity's -batchmode still wants an X display on Linux; xvfb-run supplies one.
# macOS needs neither, and has no xvfb-run.
headless() {
  if command -v xvfb-run >/dev/null 2>&1; then
    xvfb-run -a "$@"
  else
    "$@"
  fi
}
