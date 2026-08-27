# Load machine-local configuration from the repo's untracked .env file.
#
# Nothing in this repository may assume anyone's directory layout. Paths that
# differ between machines live in `.env` (gitignored); `.env.example` documents
# every key. Values already present in the environment always win, so a one-off
# `ARMORY_PAGES_DIR=/tmp/x ./scripts/publish.sh` still overrides the file.
#
# Sourced by the shell scripts here; scripts/lib/env.mjs is the Node twin.
armory_load_env() {
  local root file line key val
  root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
  file="${ARMORY_ENV_FILE:-$root/.env}"
  [[ -f $file ]] || return 0

  while IFS= read -r line || [[ -n $line ]]; do
    line="${line%$'\r'}"
    [[ $line =~ ^[[:space:]]*(#|$) ]] && continue
    [[ $line == *=* ]] || continue
    key="${line%%=*}"
    val="${line#*=}"
    key="${key//[[:space:]]/}"
    [[ $key =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || continue
    # strip one layer of surrounding quotes, then expand a leading ~
    val="${val#[\"\']}"; val="${val%[\"\']}"
    [[ $val == "~/"* ]] && val="$HOME/${val#\~/}"
    # the real environment wins over the file
    [[ -n ${!key+set} ]] && continue
    export "$key=$val"
  done < "$file"
}
armory_load_env
