#!/usr/bin/env bash
# Local source entry point for an ALREADY verified bootstrap; public entry is bootstrap.sh.
set -euo pipefail
exec bash "$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/bootstrap.sh" "$@"
