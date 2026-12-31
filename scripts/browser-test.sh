#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
# The journey reads the letters of the development mailbox. Those that are there already are left out.
"$repository_root/scripts/dev-services.sh" seed "${COWLOOK_ADDRESS:-alice@example.test}"

output="${COWLOOK_BROWSER_OUTPUT:-/home/vscode/cowlook/testdata/browser}"
mkdir -p "$output"

# Keep the share out of the browser container. Its user may have a different UID.
container=$(docker create --init --network host --shm-size=1g --user pwuser \
    --mount "type=bind,src=$repository_root/tests/browser,dst=/home/pwuser/tests,readonly" \
    --workdir /home/pwuser -e "BROWSERS=${BROWSERS:-chromium}" \
    -e COWLOOK_URL -e COWLOOK_ADDRESS -e COWLOOK_PASSWORD -e COWLOOK_CALENDAR_SERVER -e COWLOOK_HOSTILE_ADDRESS -e STEPS -e GITHUB_ACTIONS -e NODE_PATH=/home/pwuser/node_modules \
    mcr.microsoft.com/playwright:v1.66.1-noble \
    bash -ec 'mkdir out && npm install --ignore-scripts --no-fund --no-audit playwright-core@1.66.1 axe-core@4.10.3
        [[ "${STEPS:-}" = "hostile mail" ]] || node tests/smoke.cjs
        # In another mailbox, because the server answers one person only so often in a minute.
        [[ -n "${STEPS:-}" && "$STEPS" != "hostile mail" ]] || COWLOOK_ADDRESS="${COWLOOK_HOSTILE_ADDRESS:-bob@example.test}" node tests/hostile.cjs')
trap 'docker rm --force "$container" >/dev/null' EXIT
status=0
docker start --attach "$container" || status=$?
docker cp "$container:/home/pwuser/out/." "$output"
exit "$status"
