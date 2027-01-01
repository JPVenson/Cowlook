#!/usr/bin/env bash
# Puts the end of a log onto the page of a run on GitHub. Everybody can read that, and the log only who has signed in.
# Usage: scripts/ci-explain.sh <title> <log>
set -Eeuo pipefail
[[ $# == 2 && -f $2 ]] || { sed -n '3s/^# *//p' "${BASH_SOURCE[0]}" >&2; exit 64; }

# The line with the reason first, because logs of containers can come after it.
{ grep -E 'stopped at line [0-9]+' "$2" | head -n 3 || true; tail -n 40 "$2"; } | cut -c1-300 |
    sed 's/\x1b\[[0-9;?]*[a-zA-Z]//g; s/%/%25/g; s/\r//g' | awk -v title="$1" 'BEGIN { printf "::error title=%s::", title } { printf "%s%%0A", $0 } END { print "" }'
