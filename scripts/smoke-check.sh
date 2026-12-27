#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
dotnet run --project "$repository_root/tests/Cowlook.Smoke" --configuration Release --no-launch-profile "$@"
