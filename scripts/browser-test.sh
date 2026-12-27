#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
output="${COWLOOK_BROWSER_OUTPUT:-/home/vscode/cowlook/testdata/browser}"
mkdir -p "$output"

# Keep the share out of the browser container. Its user may have a different UID.
container=$(docker create --init --network host --shm-size=1g --user pwuser \
    --mount "type=bind,src=$repository_root/tests/browser/smoke.cjs,dst=/home/pwuser/smoke.cjs,readonly" \
    --workdir /home/pwuser -e "BROWSERS=${BROWSERS:-chromium}" \
    mcr.microsoft.com/playwright:v1.66.1-noble \
    bash -ec 'mkdir out && npm install --ignore-scripts --no-fund --no-audit playwright-core@1.66.1 && node smoke.cjs')
trap 'docker rm --force "$container" >/dev/null' EXIT
status=0
docker start --attach "$container" || status=$?
docker cp "$container:/home/pwuser/out/." "$output"
exit "$status"
