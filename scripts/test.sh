#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repository_root"

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export COWLOOK_CONFIG_FILE=
dotnet restore Cowlook.slnx --locked-mode --disable-build-servers -m:1
dotnet build Cowlook.slnx --configuration Release --no-restore --disable-build-servers -m:1 -warnaserror
scripts/smoke-check.sh --no-build --no-restore
dotnet test --solution Cowlook.slnx --configuration Release --no-build --no-restore

(
    cd src/Cowlook.Server
    export ASPNETCORE_ENVIRONMENT=Production
    export Cowlook__Hosting__PublicUrl=https://cowlook.invalid/
    server=(timeout 15s dotnet bin/Release/net11.0/Cowlook.Server.dll check-config)
    "${server[@]}" --config appsettings.json
    status=0
    output=$(Cowlook__Session__IdleTimeout=00:01:00 "${server[@]}" 2>&1) || status=$?
    [[ $status == 78 && $output == *CFG340* ]]
    status=0
    output=$("${server[@]}" --unknown 2>&1) || status=$?
    [[ $status == 64 && $output == *Usage* ]]
    echo "Configuration command checks passed."
)
