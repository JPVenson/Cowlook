#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repository_root"

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export COWLOOK_CONFIG_FILE=
dotnet restore Cowlook.slnx --locked-mode --disable-build-servers -m:1
# Everything is compiled anew, since files that are up to date keep their warnings to themselves.
dotnet build Cowlook.slnx --configuration Release --no-restore --no-incremental --disable-build-servers -m:1 -warnaserror
# Cowlook.Integration.Tests starts its own PostgreSQL and therefore needs Docker.
dotnet test --solution Cowlook.slnx --configuration Release --no-build --no-restore

(
    cd src/Cowlook.Server
    export ASPNETCORE_ENVIRONMENT=Production COWLOOK_ROOT_DIRECTORY="$repository_root/artifacts/check-config"
    trap 'rm -rf "$repository_root/artifacts/check-config"' EXIT
    mkdir -p "$COWLOOK_ROOT_DIRECTORY"/{config,data,keys,secrets}
    echo 'not-a-real-password' > "$COWLOOK_ROOT_DIRECTORY/secrets/db.password"
    echo 'not-a-real-token-but-long-enough-for-one' > "$COWLOOK_ROOT_DIRECTORY/secrets/broker.token"
    file="$COWLOOK_ROOT_DIRECTORY/config/cowlook.json"
    cat > "$file" <<'JSON'
{
  "Cowlook": {
    "Hosting": { "PublicUrl": "https://webmail.example.org/", "TrustedProxies": [ "172.30.0.1" ] },
    "BackEnds": {
      "mailcow": { "Type": "mailcow", "Hostname": "mail.example.org", "OAuth2": { "ClientId": "3f9a1c0b7d2e" } }
    }
  }
}
JSON

    # expect <exit code> <text in the output> <arguments...>
    expect() {
        local code=$1 text=$2 status=0 output
        shift 2
        output=$(timeout 15s dotnet bin/Release/net11.0/Cowlook.Server.dll "$@" 2>&1) || status=$?
        [[ $status == "$code" && $output == *"$text"* ]] || { echo "check failed: $* gave $status"; echo "$output"; exit 1; }
    }
    expect 0 'Result: 0 errors, 0 warnings.' check-config --config "$file" --strict
    expect 78 'CFG400' check-config --config "$file" --broker
    expect 78 'CFG100' check-config --config /nonexistent
    expect 64 'Usage' check-config --unknown
    Cowlook__Session__IdleTimeout=00:01:00 expect 78 'CFG204' serve --config "$file"
    echo "Configuration command checks passed."
)
