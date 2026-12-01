#!/usr/bin/env bash
# Source this helper, then call bom_load_renderer_env PATH. Never eval/source the data file.
bom_load_renderer_env() {
  local config_path="$1" line key value number=0
  local double_quoted='^"([^"]*)"[[:space:]]*(#.*)?$'
  local single_quoted="^'([^']*)'[[:space:]]*(#.*)?$"
  [[ -f "$config_path" ]] || return 0
  while IFS= read -r line || [[ -n "$line" ]]; do
    number=$((number + 1))
    line="${line%$'\r'}"
    [[ "$line" =~ ^[[:space:]]*($|\#) ]] && continue
    if [[ ! "$line" =~ ^[[:space:]]*(export[[:space:]]+)?([a-zA-Z_][a-zA-Z_0-9]*)=(.*)$ ]]; then
      printf 'Invalid renderer.env assignment at line %s; values omitted.\n' "$number" >&2
      return 1
    fi
    key="${BASH_REMATCH[2]}"
    case "$key" in
      BASH_ENV|ENV|LD_PRELOAD|PYTHONPATH|PYTHONHOME|SHELLOPTS)
        printf 'Unsafe process-control key at line %s; value omitted.\n' "$number" >&2
        return 1 ;;
    esac
    value="${BASH_REMATCH[3]}"
    value="${value#"${value%%[![:space:]]*}"}"
    value="${value%"${value##*[![:space:]]}"}"
    # Values are literal. Matching surrounding quotes are optional; expansions/commands are never executed.
    if [[ "$value" =~ $double_quoted ]] || [[ "$value" =~ $single_quoted ]]; then
      value="${BASH_REMATCH[1]}"
    elif [[ "$value" == \"* || "$value" == \'* ]]; then
      printf 'Invalid renderer.env quoting at line %s; values omitted.\n' "$number" >&2
      return 1
    else
      value="${value%%[[:space:]]#*}"
      value="${value%"${value##*[![:space:]]}"}"
    fi
    if ! export "$key=$value" 2>/dev/null; then
      printf 'Cannot export renderer.env key at line %s; values omitted.\n' "$number" >&2
      return 1
    fi
  done < "$config_path"
}
