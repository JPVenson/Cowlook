#!/usr/bin/env bash
# Run after the locked restore. Docker needs a containerd image store and Arm64 support.
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

# The index for aspnet:11.0-resolute-chiseled-extra includes ICU and time zone data.
base=mcr.microsoft.com/dotnet/aspnet@sha256:62902a8f21a98ade71a906ba685357939da9c385528ca7b36a3708f04e676e7f
tag=${GITHUB_SHA:-$(git rev-parse HEAD)}
export SOURCE_DATE_EPOCH=${SOURCE_DATE_EPOCH:-$(git show -s --format=%ct HEAD)}

# Use the two runtime identifiers on the server project. A command-line RID
# would also change the target of the WebAssembly client.
dotnet publish src/Cowlook.Server -c Release --no-restore -t:PublishContainer \
    -p:ContainerRegistry= -p:ContainerRepository=cowlook -p:ContainerImageTag="$tag" \
    -p:ContainerBaseImage="$base" -p:ContainerFamily= -p:ContainerUser=1654:1654 \
    -p:ContainerPublishInParallel=false -p:BlazorWebAssemblyOmitDebugProxyOutput=true

for rid in linux-x64 linux-arm64; do
    publish="src/Cowlook.Server/bin/Release/net11.0/$rid/publish"
    if [[ -e "$publish/BlazorDebugProxy" || -e "$publish/appsettings.Development.json" ]]; then
        echo "Development files in $rid publish" >&2
        exit 1
    fi
    scripts/ci-size.py "$publish/wwwroot"
done

check_image() (
    platform=$1
    echo "Starting production image for $platform"
    container=$(docker run --detach --pull=never --platform "$platform" \
        --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges \
        --env Cowlook__Hosting__PublicUrl=https://cowlook.invalid/ \
        --publish 127.0.0.1::8080 "cowlook:$tag")
    trap 'docker rm --force "$container" >/dev/null' EXIT
    [[ $(docker inspect --format '{{.Config.User}}' "$container") == 1654:1654 ]]
    if ! address=$(docker port "$container" 8080/tcp) || \
       ! curl --silent --show-error --fail --retry 20 --retry-delay 1 --retry-all-errors \
        --max-time 10 "http://$address/health"; then
        docker logs "$container" >&2
        exit 1
    fi
    echo
)
check_image linux/amd64
check_image linux/arm64
