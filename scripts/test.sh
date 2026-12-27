#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repository_root"

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export COWLOOK_CONFIG_FILE=
dotnet restore Cowlook.slnx --locked-mode --disable-build-servers -m:1
dotnet build Cowlook.slnx --configuration Release --no-restore --disable-build-servers -m:1 -warnaserror
# Cowlook.Integration.Tests starts its own PostgreSQL and therefore needs Docker.
dotnet test --solution Cowlook.slnx --configuration Release --no-build --no-restore

(
    cd src/Cowlook.Server
    export ASPNETCORE_ENVIRONMENT=Production
    export Cowlook__Hosting__PublicUrl=https://cowlook.invalid/
    password_file="$repository_root/artifacts/check-config.password"
    mkdir -p "${password_file%/*}"
    echo 'not-a-real-password' > "$password_file"
    trap 'rm -f "$password_file"' EXIT
    export Cowlook__Storage__Database__PasswordFile="$password_file"
    server=(timeout 15s dotnet bin/Release/net11.0/Cowlook.Server.dll check-config)
    "${server[@]}" --config appsettings.json
    status=0
    output=$(Cowlook__Session__IdleTimeout=00:01:00 "${server[@]}" 2>&1) || status=$?
    [[ $status == 78 && $output == *CFG340* ]]
    status=0
    output=$(Cowlook__Storage__Database__PasswordFile=/nonexistent "${server[@]}" 2>&1) || status=$?
    [[ $status == 78 && $output == *CFG400* ]]
    status=0
    output=$("${server[@]}" --unknown 2>&1) || status=$?
    [[ $status == 64 && $output == *Usage* ]]
    echo "Configuration command checks passed."
)
